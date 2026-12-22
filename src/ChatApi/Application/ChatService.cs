using System.Security.Cryptography;
using System.Text;

using ChatApi.Data;
using ChatApi.Domain;

using Microsoft.AspNetCore.WebUtilities;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Сценарии диалогов, сообщений и оценки CSAT.
/// </summary>
public sealed class ChatService(
    Database database,
    ConversationRepository conversations,
    MessageRepository messages,
    RatingRepository ratings,
    OperatorRepository operators,
    AnalyticsRepository analytics,
    IChatEvents events,
    ChatMetrics metrics,
    BusinessMetricsService businessMetrics,
    ILogger<ChatService> logger)
{
    private const int DefaultWaitSeconds = 300;
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromDays(7);

    public async Task<CreateConversationResult> CreateAsync(
        string? initialText,
        string? sourceUrl,
        CancellationToken cancellationToken)
    {
        string text = Validation.RequiredText(initialText, "text", 4000);
        string? source = Validation.SourceUrl(sourceUrl);
        Guid conversationId = Guid.NewGuid();
        string visitorToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(visitorToken));

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        await conversations.CreateAsync(connection, transaction, conversationId, source, cancellationToken);
        await operators.CreateVisitorAccessAsync(connection, transaction, conversationId, tokenHash, cancellationToken);
        Message firstMessage = await messages.AddAsync(
            connection,
            transaction,
            conversationId,
            MessageAuthorType.Visitor,
            "Посетитель",
            null,
            text,
            cancellationToken);
        await analytics.AppendAsync(
            connection,
            transaction,
            conversationId,
            AnalyticsEventType.ConversationCreated,
            null,
            null,
            null,
            cancellationToken);
        await analytics.AppendAsync(
            connection,
            transaction,
            conversationId,
            AnalyticsEventType.MessageSent,
            null,
            firstMessage.Id,
            null,
            cancellationToken);

        Conversation conversation = await conversations.GetByIdAsync(
            connection,
            conversationId,
            cancellationToken,
            transaction) ?? throw new InvalidOperationException("Созданный диалог не найден.");
        int position = await conversations.GetQueuePositionAsync(connection, conversation.CreatedAt, cancellationToken);
        QueueInfo queue = await BuildQueueAsync(connection, position, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        metrics.ConversationCreated();
        await events.ConversationChangedAsync(conversationId, CancellationToken.None);

        return new CreateConversationResult(new ConversationDetails(conversation, queue), visitorToken);
    }

    public async Task<ConversationDetails> GetAsync(
        Actor actor,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        return await GetDetailsAsync(connection, actor, conversationId, cancellationToken);
    }

    public async Task<ConversationPage> ListAsync(
        Guid operatorId,
        ConversationStatus? status,
        bool assignedToMe,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        ConversationCursor? after = CursorCodec.Decode(cursor);
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        IReadOnlyList<Conversation> found = await conversations.ListAsync(
            connection,
            status,
            assignedToMe,
            operatorId,
            limit + 1,
            after,
            cancellationToken);

        string? nextCursor = null;
        IReadOnlyList<Conversation> items = found;
        if (found.Count > limit)
        {
            items = found.Take(limit).ToArray();
            nextCursor = CursorCodec.Encode(ConversationCursor.FromConversation(items[^1]));
        }

        return new ConversationPage(items, nextCursor);
    }

    public async Task<ConversationDetails> UpdateStatusAsync(
        Actor actor,
        Guid conversationId,
        string? statusText,
        string? resolutionText,
        CancellationToken cancellationToken)
    {
        ConversationStatus requested = ParseRequestedStatus(statusText);
        EnsureAccess(actor, conversationId);
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        Conversation existing = await conversations.GetByIdAsync(connection, conversationId, cancellationToken)
            ?? throw ApiException.NotFound("Диалог не найден.");

        if (requested == ConversationStatus.Active)
        {
            if (actor.Type != ActorType.Operator || actor.OperatorId is null)
            {
                throw ApiException.Forbidden("Только оператор может взять диалог в работу.");
            }

            if (!string.IsNullOrWhiteSpace(resolutionText))
            {
                throw ApiException.Validation("resolution", "Поле недопустимо при взятии диалога.");
            }

            return await TakeAsync(connection, actor, existing, cancellationToken);
        }

        ResolutionType resolution = ParseResolution(resolutionText);
        if (actor.Type == ActorType.Operator && resolution == ResolutionType.KnowledgeBase)
        {
            throw ApiException.Forbidden("Оператор не может выбрать итог knowledge-base.");
        }

        return await CloseAsync(connection, actor, existing, resolution, cancellationToken);
    }

    public async Task<IReadOnlyList<Message>> ListMessagesAsync(
        Actor actor,
        Guid conversationId,
        Guid? after,
        int limit,
        CancellationToken cancellationToken)
    {
        EnsureAccess(actor, conversationId);
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        if (await conversations.GetByIdAsync(connection, conversationId, cancellationToken) is null)
        {
            throw ApiException.NotFound("Диалог не найден.");
        }

        long? afterMessageNo = null;
        if (after is not null)
        {
            afterMessageNo = await messages.FindMessageNoAsync(connection, conversationId, after.Value, cancellationToken);
            if (afterMessageNo is null)
            {
                throw ApiException.Validation("after", "Сообщение не найдено в этом диалоге.");
            }
        }

        return await messages.ListAsync(connection, conversationId, afterMessageNo, limit, cancellationToken);
    }

    public async Task<Message> SendMessageAsync(
        Actor actor,
        Guid conversationId,
        string? textValue,
        CancellationToken cancellationToken)
    {
        string text = Validation.RequiredText(textValue, "text", 4000);
        EnsureAccess(actor, conversationId);
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        Conversation conversation = await conversations.GetByIdAsync(connection, conversationId, cancellationToken)
            ?? throw ApiException.NotFound("Диалог не найден.");

        string authorName;
        Guid? authorOperatorId;
        if (actor.Type == ActorType.Visitor)
        {
            if (conversation.Status == ConversationStatus.Closed)
            {
                throw ApiException.Conflict("В закрытый диалог нельзя отправлять сообщения.");
            }

            authorName = "Посетитель";
            authorOperatorId = null;
        }
        else
        {
            if (conversation.Status != ConversationStatus.Active)
            {
                throw ApiException.Conflict("Оператор может писать только в активный диалог.");
            }

            if (conversation.AssignedOperatorId != actor.OperatorId)
            {
                throw ApiException.Forbidden("Диалог назначен другому оператору.");
            }

            authorName = string.IsNullOrWhiteSpace(actor.OperatorName) ? "Оператор" : actor.OperatorName;
            authorOperatorId = actor.OperatorId;
        }

        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        bool firstOperatorResponse = actor.Type == ActorType.Operator
            && !await messages.HasOperatorMessageAsync(
                connection,
                transaction,
                conversationId,
                cancellationToken);
        Message message = await messages.AddAsync(
            connection,
            transaction,
            conversationId,
            actor.Type == ActorType.Visitor ? MessageAuthorType.Visitor : MessageAuthorType.Operator,
            authorName,
            authorOperatorId,
            text,
            cancellationToken);
        await conversations.TouchAsync(connection, transaction, conversationId, cancellationToken);
        await analytics.AppendAsync(
            connection,
            transaction,
            conversationId,
            AnalyticsEventType.MessageSent,
            actor.OperatorId,
            message.Id,
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await events.MessageCreatedAsync(conversationId, message, CancellationToken.None);
        await events.ConversationChangedAsync(conversationId, CancellationToken.None);
        if (firstOperatorResponse)
        {
            await businessMetrics.RefreshAggregatesSafelyAsync(CancellationToken.None);
        }

        return message;
    }

    public async Task<Rating> PutRatingAsync(
        Actor actor,
        Guid conversationId,
        int? scoreValue,
        string? commentValue,
        CancellationToken cancellationToken)
    {
        if (actor.Type != ActorType.Visitor)
        {
            throw ApiException.Forbidden("Оценку может поставить только посетитель.");
        }

        short score = Validation.Score(scoreValue);
        string? comment = Validation.OptionalText(commentValue, "comment", 500);

        EnsureAccess(actor, conversationId);
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        Conversation conversation = await conversations.GetByIdAsync(connection, conversationId, cancellationToken)
            ?? throw ApiException.NotFound("Диалог не найден.");
        if (conversation.Status != ConversationStatus.Closed)
        {
            throw ApiException.Conflict("Оценка доступна только после закрытия диалога.");
        }

        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        Rating rating = await ratings.UpsertAsync(connection, transaction, conversationId, score, comment, cancellationToken);
        await analytics.AppendAsync(
            connection,
            transaction,
            conversationId,
            AnalyticsEventType.RatingSubmitted,
            null,
            null,
            score,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await events.ConversationChangedAsync(conversationId, CancellationToken.None);
        metrics.ConversationRated();
        await businessMetrics.RefreshAggregatesSafelyAsync(CancellationToken.None);
        return rating;
    }

    public async Task<int> CloseInactiveAsync(CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        IReadOnlyList<InactiveConversation> inactive = await conversations.FindInactiveAsync(
            connection,
            InactivityLimit,
            cancellationToken);
        int closed = 0;

        foreach (InactiveConversation conversation in inactive)
        {
            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
            bool changed = await conversations.TryCloseInactiveAsync(
                connection,
                transaction,
                conversation.Id,
                InactivityLimit,
                cancellationToken);
            if (!changed)
            {
                continue;
            }

            _ = await messages.AddSystemAsync(
                connection,
                transaction,
                conversation.Id,
                "Диалог закрыт по неактивности.",
                cancellationToken);
            await analytics.AppendAsync(
                connection,
                transaction,
                conversation.Id,
                AnalyticsEventType.ConversationClosed,
                null,
                null,
                null,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            metrics.ConversationClosed(conversation.Status == ConversationStatus.Waiting);
            await events.ConversationChangedAsync(conversation.Id, CancellationToken.None);
            closed++;
        }

        if (closed > 0)
        {
            await businessMetrics.RefreshAggregatesSafelyAsync(CancellationToken.None);
            logger.LogInformation("Автоматически закрыто диалогов по неактивности: {Count}.", closed);
        }

        return closed;
    }

    private async Task<ConversationDetails> TakeAsync(
        NpgsqlConnection connection,
        Actor actor,
        Conversation existing,
        CancellationToken cancellationToken)
    {
        if (existing.Status == ConversationStatus.Closed)
        {
            throw ApiException.Conflict("Закрытый диалог нельзя вернуть в работу.");
        }

        if (existing.Status == ConversationStatus.Active)
        {
            if (existing.AssignedOperatorId == actor.OperatorId)
            {
                return await GetDetailsAsync(connection, actor, existing.Id, cancellationToken);
            }

            throw ApiException.Conflict("Диалог уже взят другим оператором.");
        }

        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        bool taken = await conversations.TryTakeAsync(
            connection,
            transaction,
            existing.Id,
            actor.OperatorId!.Value,
            cancellationToken);
        if (!taken)
        {
            Conversation current = await conversations.GetByIdAsync(
                connection,
                existing.Id,
                cancellationToken,
                transaction) ?? throw ApiException.NotFound("Диалог не найден.");
            if (current.Status == ConversationStatus.Active && current.AssignedOperatorId == actor.OperatorId)
            {
                return new ConversationDetails(current, null);
            }

            throw ApiException.Conflict("Диалог уже взят другим оператором или закрыт.");
        }

        _ = await messages.AddSystemAsync(
            connection,
            transaction,
            existing.Id,
            $"Оператор {actor.OperatorName} присоединился к диалогу.",
            cancellationToken);
        await analytics.AppendAsync(
            connection,
            transaction,
            existing.Id,
            AnalyticsEventType.ConversationTaken,
            actor.OperatorId,
            null,
            null,
            cancellationToken);
        Conversation updated = await conversations.GetByIdAsync(
            connection,
            existing.Id,
            cancellationToken,
            transaction) ?? throw new InvalidOperationException("Обновлённый диалог не найден.");
        await transaction.CommitAsync(cancellationToken);
        metrics.ConversationTaken();
        await events.ConversationChangedAsync(existing.Id, CancellationToken.None);
        return new ConversationDetails(updated, null);
    }

    private async Task<ConversationDetails> CloseAsync(
        NpgsqlConnection connection,
        Actor actor,
        Conversation existing,
        ResolutionType resolution,
        CancellationToken cancellationToken)
    {
        if (existing.Status == ConversationStatus.Closed)
        {
            return await GetDetailsAsync(connection, actor, existing.Id, cancellationToken);
        }

        bool wasWaiting = existing.Status == ConversationStatus.Waiting;
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        bool closed = await conversations.TryCloseAsync(
            connection,
            transaction,
            existing.Id,
            resolution,
            cancellationToken);
        if (!closed)
        {
            Conversation current = await conversations.GetByIdAsync(
                connection,
                existing.Id,
                cancellationToken,
                transaction) ?? throw ApiException.NotFound("Диалог не найден.");
            return new ConversationDetails(current, null);
        }

        _ = await messages.AddSystemAsync(
            connection,
            transaction,
            existing.Id,
            "Диалог закрыт.",
            cancellationToken);
        await analytics.AppendAsync(
            connection,
            transaction,
            existing.Id,
            AnalyticsEventType.ConversationClosed,
            actor.OperatorId,
            null,
            null,
            cancellationToken);
        Conversation updated = await conversations.GetByIdAsync(
            connection,
            existing.Id,
            cancellationToken,
            transaction) ?? throw new InvalidOperationException("Обновлённый диалог не найден.");
        await transaction.CommitAsync(cancellationToken);
        metrics.ConversationClosed(wasWaiting);
        await events.ConversationChangedAsync(existing.Id, CancellationToken.None);
        await businessMetrics.RefreshAggregatesSafelyAsync(CancellationToken.None);
        return new ConversationDetails(updated, null);
    }

    private async Task<ConversationDetails> GetDetailsAsync(
        NpgsqlConnection connection,
        Actor actor,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        EnsureAccess(actor, conversationId);
        Conversation conversation = await conversations.GetByIdAsync(connection, conversationId, cancellationToken)
            ?? throw ApiException.NotFound("Диалог не найден.");

        QueueInfo? queue = null;
        if (actor.Type == ActorType.Visitor && conversation.Status == ConversationStatus.Waiting)
        {
            int position = await conversations.GetQueuePositionAsync(connection, conversation.CreatedAt, cancellationToken);
            queue = await BuildQueueAsync(connection, position, cancellationToken);
        }

        return new ConversationDetails(conversation, queue);
    }

    private async Task<QueueInfo> BuildQueueAsync(
        NpgsqlConnection connection,
        int position,
        CancellationToken cancellationToken)
    {
        double? averageSeconds = await conversations.GetAverageFirstResponseSecondsAsync(connection, cancellationToken);
        double baseSeconds = averageSeconds is > 0 ? averageSeconds.Value : DefaultWaitSeconds;
        double rawSeconds = position * baseSeconds;
        int rounded = (int)(Math.Round(rawSeconds / 30.0, MidpointRounding.AwayFromZero) * 30);
        return new QueueInfo(position, Math.Max(60, rounded));
    }

    // Проверка доступа выполняется до чтения диалога: иначе ответы на чужой
    // и несуществующий диалог различаются и позволяют перечислять ресурсы.
    private static void EnsureAccess(Actor actor, Guid conversationId)
    {
        if (actor.Type == ActorType.Visitor && actor.VisitorConversationId != conversationId)
        {
            throw ApiException.Forbidden("Нет доступа к этому диалогу.");
        }
    }

    private static ConversationStatus ParseRequestedStatus(string? value)
    {
        string status = (value ?? string.Empty).Trim();
        return status switch
        {
            "active" => ConversationStatus.Active,
            "closed" => ConversationStatus.Closed,
            _ => throw ApiException.Validation("status", "Допустимые значения: active, closed."),
        };
    }

    private static ResolutionType ParseResolution(string? value)
    {
        string resolution = (value ?? string.Empty).Trim();
        return resolution switch
        {
            "operator" => ResolutionType.Operator,
            "knowledge-base" => ResolutionType.KnowledgeBase,
            "unresolved" => ResolutionType.Unresolved,
            _ => throw ApiException.Validation(
                "resolution",
                "Допустимые значения: operator, knowledge-base, unresolved."),
        };
    }
}