using System.Globalization;

using ChatApi.Application;
using ChatApi.Domain;

namespace ChatApi.Presentation;

/// <summary>
///  HTTP-методы из API.yaml.
/// </summary>
public static class ChatEndpoints
{
    private const int ConversationsPerMinute = 5;
    private const int MessagesPerMinute = 20;
    private const int LoginsPerMinute = 10;
    private const int RegistrationsPerMinute = 3;

    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/v1/conversations", CreateConversationAsync);
        endpoints.MapGet("/v1/conversations", ListConversationsAsync);
        endpoints.MapGet("/v1/conversations/{conversationId:guid}", GetConversationAsync);
        endpoints.MapPatch("/v1/conversations/{conversationId:guid}", UpdateConversationAsync);
        endpoints.MapGet("/v1/conversations/{conversationId:guid}/messages", ListMessagesAsync);
        endpoints.MapPost("/v1/conversations/{conversationId:guid}/messages", CreateMessageAsync);
        endpoints.MapPut("/v1/conversations/{conversationId:guid}/rating", PutRatingAsync);
        endpoints.MapGet("/v1/knowledge-base/articles", SearchArticlesAsync);
        endpoints.MapGet("/v1/knowledge-base/articles/{articleId:guid}", GetArticleAsync);
        endpoints.MapPost("/v1/operators", RegisterOperatorAsync);
        endpoints.MapPost("/v1/operator-sessions", CreateOperatorSessionAsync);
        endpoints.MapDelete("/v1/operator-sessions/{sessionId:guid}", DeleteOperatorSessionAsync);
        endpoints.MapFallback(() => Results.Json(
            new ErrorResponse("not-found", "Ресурс не найден."),
            statusCode: StatusCodes.Status404NotFound));
        return endpoints;
    }

    private static async Task<IResult> CreateConversationAsync(
        CreateConversationRequest request,
        HttpContext http,
        ChatService chatService,
        IdempotencyService idempotency,
        RateLimiter rateLimiter,
        CancellationToken cancellationToken)
    {
        string fingerprint = string.Join(
            '|',
            "POST /v1/conversations",
            (request.Text ?? string.Empty).Trim(),
            (request.SourceUrl ?? string.Empty).Trim());
        IdempotencyHandle? handle = await idempotency.PrepareAsync(
            http.Request,
            fingerprint,
            ConversationCreationScope(http),
            cancellationToken);
        if (handle?.Cached is { } cached)
        {
            return Replay(http, cached, $"/v1/conversations/{cached.ActorId}");
        }

        if (!rateLimiter.TryAcquire(
            $"conversations:{ClientIp(http)}",
            ConversationsPerMinute,
            TimeSpan.FromMinutes(1),
            out int retryAfterSeconds))
        {
            throw ApiException.RateLimited(retryAfterSeconds);
        }

        CreateConversationResult result = await chatService.CreateAsync(
            request.Text,
            request.SourceUrl,
            cancellationToken);
        ConversationCreatedResponse response = new(result.Details.ToResponse(), result.VisitorToken);
        if (handle is not null)
        {
            await idempotency.SaveAsync(
                handle,
                result.Details.Conversation.Id,
                StatusCodes.Status201Created,
                response,
                cancellationToken);
        }

        return Results.Created($"/v1/conversations/{result.Details.Conversation.Id}", response);
    }

    private static async Task<IResult> ListConversationsAsync(
        HttpContext http,
        RequestAuthenticator authenticator,
        ChatService chatService,
        CancellationToken cancellationToken)
    {
        Actor actor = await authenticator.RequireOperatorAsync(http, cancellationToken);
        ConversationStatus? status = ParseStatusFilter(http);
        bool assignedToMe = ParseBoolean(http, "assigned-to-me");
        string? cursor = EmptyToNull(http.Request.Query["cursor"]);
        int limit = ParseLimit(http, "limit", 20, 1, 100);
        ConversationPage page = await chatService.ListAsync(
            actor.OperatorId!.Value,
            status,
            assignedToMe,
            cursor,
            limit,
            cancellationToken);
        ConversationPageResponse response = new(
            page.Items.Select(conversation => conversation.ToResponse()).ToArray(),
            page.NextCursor);
        return Results.Ok(response);
    }

    private static async Task<IResult> GetConversationAsync(
        Guid conversationId,
        HttpContext http,
        RequestAuthenticator authenticator,
        ChatService chatService,
        CancellationToken cancellationToken)
    {
        Actor actor = await authenticator.RequireActorAsync(http, cancellationToken);
        ConversationDetails details = await chatService.GetAsync(actor, conversationId, cancellationToken);
        return Results.Ok(details.ToResponse());
    }

    private static async Task<IResult> UpdateConversationAsync(
        Guid conversationId,
        UpdateConversationRequest request,
        HttpContext http,
        RequestAuthenticator authenticator,
        ChatService chatService,
        CancellationToken cancellationToken)
    {
        Actor actor = await authenticator.RequireActorAsync(http, cancellationToken);
        ConversationDetails details = await chatService.UpdateStatusAsync(
            actor,
            conversationId,
            request.Status,
            request.Resolution,
            cancellationToken);
        return Results.Ok(details.ToResponse());
    }

    private static async Task<IResult> ListMessagesAsync(
        Guid conversationId,
        HttpContext http,
        RequestAuthenticator authenticator,
        ChatService chatService,
        CancellationToken cancellationToken)
    {
        Actor actor = await authenticator.RequireActorAsync(http, cancellationToken);
        Guid? after = ParseOptionalGuid(http, "after");
        int limit = ParseLimit(http, "limit", 50, 1, 100);
        IReadOnlyList<Message> found = await chatService.ListMessagesAsync(
            actor,
            conversationId,
            after,
            limit,
            cancellationToken);
        return Results.Ok(new MessageListResponse(found.Select(message => message.ToResponse()).ToArray()));
    }

    private static async Task<IResult> CreateMessageAsync(
        Guid conversationId,
        CreateMessageRequest request,
        HttpContext http,
        RequestAuthenticator authenticator,
        ChatService chatService,
        IdempotencyService idempotency,
        RateLimiter rateLimiter,
        CancellationToken cancellationToken)
    {
        Actor actor = await authenticator.RequireActorAsync(http, cancellationToken);
        string fingerprint = string.Join(
            '|',
            "POST /v1/conversations/messages",
            conversationId.ToString("D"),
            actor.Type.ToString(),
            actor.OperatorId?.ToString("D") ?? actor.VisitorConversationId?.ToString("D"),
            (request.Text ?? string.Empty).Trim());
        IdempotencyHandle? handle = await idempotency.PrepareAsync(
            http.Request,
            fingerprint,
            MessageCreationScope(actor),
            cancellationToken);
        if (handle?.Cached is { } cached)
        {
            return Replay(http, cached, $"/v1/conversations/{cached.ActorId}/messages");
        }

        if (!rateLimiter.TryAcquire(
            $"messages:{conversationId:D}",
            MessagesPerMinute,
            TimeSpan.FromMinutes(1),
            out int retryAfterSeconds))
        {
            throw ApiException.RateLimited(retryAfterSeconds);
        }

        Message message = await chatService.SendMessageAsync(actor, conversationId, request.Text, cancellationToken);
        MessageResponse response = message.ToResponse();
        if (handle is not null)
        {
            await idempotency.SaveAsync(
                handle,
                conversationId,
                StatusCodes.Status201Created,
                response,
                cancellationToken);
        }

        return Results.Created($"/v1/conversations/{conversationId}/messages", response);
    }

    private static async Task<IResult> PutRatingAsync(
        Guid conversationId,
        PutRatingRequest request,
        HttpContext http,
        RequestAuthenticator authenticator,
        ChatService chatService,
        CancellationToken cancellationToken)
    {
        Actor actor = await authenticator.RequireVisitorAsync(http, cancellationToken);
        Rating rating = await chatService.PutRatingAsync(
            actor,
            conversationId,
            request.Score,
            request.Comment,
            cancellationToken);
        return Results.Ok(new RatingResponse(rating.Score, rating.Comment, rating.CreatedAt));
    }

    private static async Task<IResult> SearchArticlesAsync(
        HttpContext http,
        RequestAuthenticator authenticator,
        KnowledgeBaseService knowledgeBase,
        CancellationToken cancellationToken)
    {
        _ = await authenticator.RequireActorAsync(http, cancellationToken);
        string query = http.Request.Query["query"].ToString();
        int limit = ParseLimit(http, "limit", 3, 1, 10);
        IReadOnlyList<KnowledgeArticleSummary> found = await knowledgeBase.SearchAsync(query, limit, cancellationToken);
        return Results.Ok(new ArticleListResponse(found.Select(article => article.ToResponse()).ToArray()));
    }

    private static async Task<IResult> GetArticleAsync(
        Guid articleId,
        HttpContext http,
        RequestAuthenticator authenticator,
        KnowledgeBaseService knowledgeBase,
        CancellationToken cancellationToken)
    {
        _ = await authenticator.RequireActorAsync(http, cancellationToken);
        KnowledgeArticle article = await knowledgeBase.GetAsync(articleId, cancellationToken);
        return Results.Ok(article.ToResponse());
    }

    private static async Task<IResult> RegisterOperatorAsync(
        OperatorRegistrationRequest request,
        HttpContext http,
        OperatorRegistrationService registrations,
        RateLimiter rateLimiter,
        CancellationToken cancellationToken)
    {
        if (!rateLimiter.TryAcquire(
            $"registration:{ClientIp(http)}",
            RegistrationsPerMinute,
            TimeSpan.FromMinutes(1),
            out int retryAfterSeconds))
        {
            throw ApiException.RateLimited(retryAfterSeconds);
        }

        await registrations.RegisterAsync(
            request.Email,
            request.Password,
            request.DisplayName,
            ClientIp(http),
            cancellationToken);

        // Ответ одинаков для нового и уже занятого адреса: регистрация не должна
        // позволять перечислять существующих пользователей.
        return Results.Accepted(value: new OperatorRegistrationResponse(
            "accepted",
            "Заявка на регистрацию принята. Если адрес ещё не занят, аккаунт создан."));
    }

    private static async Task<IResult> CreateOperatorSessionAsync(
        OperatorLoginRequest request,
        HttpContext http,
        OperatorSessionService sessions,
        RateLimiter rateLimiter,
        CancellationToken cancellationToken)
    {
        if (!rateLimiter.TryAcquire(
            $"login:{ClientIp(http)}",
            LoginsPerMinute,
            TimeSpan.FromMinutes(1),
            out int retryAfterSeconds))
        {
            throw ApiException.RateLimited(retryAfterSeconds);
        }

        OperatorSessionResult session = await sessions.LoginAsync(
            request.Email,
            request.Password,
            ClientIp(http),
            cancellationToken);
        return Results.Created($"/v1/operator-sessions/{session.SessionId}", session.ToResponse());
    }

    private static async Task<IResult> DeleteOperatorSessionAsync(
        Guid sessionId,
        HttpContext http,
        RequestAuthenticator authenticator,
        OperatorSessionService sessions,
        CancellationToken cancellationToken)
    {
        Actor actor = await authenticator.RequireOperatorAsync(http, cancellationToken);
        await sessions.LogoutAsync(actor, sessionId, cancellationToken);
        return Results.NoContent();
    }

    private static IResult Replay(HttpContext http, CachedResponse cached, string? location)
    {
        if (!string.IsNullOrEmpty(location))
        {
            http.Response.Headers.Location = location;
        }

        return Results.Content(cached.Body, "application/json", statusCode: cached.StatusCode);
    }

    private static string ClientIp(HttpContext http) =>
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    // Ключ идемпотентности действует только в области своего клиента. Для
    // анонимного создания диалога актора ещё нет, поэтому областью служит IP,
    // который в production берётся из доверенного X-Forwarded-For.
    private static string ConversationCreationScope(HttpContext http) =>
        $"POST /v1/conversations|anonymous:{ClientIp(http)}";

    private static string MessageCreationScope(Actor actor)
    {
        string actorKey = actor.Type == ActorType.Operator
            ? $"operator:{actor.OperatorId?.ToString("D")}"
            : $"visitor:{actor.VisitorConversationId?.ToString("D")}";
        return $"POST /v1/conversations/messages|{actorKey}";
    }

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int ParseLimit(HttpContext http, string name, int defaultValue, int minimum, int maximum)
    {
        string value = http.Request.Query[name].ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            || parsed < minimum
            || parsed > maximum)
        {
            throw ApiException.Validation(name, $"Целое число от {minimum} до {maximum}.");
        }

        return parsed;
    }

    private static bool ParseBoolean(HttpContext http, string name)
    {
        string value = http.Request.Query[name].ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!bool.TryParse(value, out bool parsed))
        {
            throw ApiException.Validation(name, "Ожидается true или false.");
        }

        return parsed;
    }

    private static Guid? ParseOptionalGuid(HttpContext http, string name)
    {
        string value = http.Request.Query[name].ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Guid.TryParse(value, out Guid parsed)
            ? parsed
            : throw ApiException.Validation(name, "Ожидается UUID.");
    }

    private static ConversationStatus? ParseStatusFilter(HttpContext http)
    {
        string value = http.Request.Query["status"].ToString().Trim();
        if (value.Length == 0)
        {
            return null;
        }

        return value switch
        {
            "waiting" => ConversationStatus.Waiting,
            "active" => ConversationStatus.Active,
            "closed" => ConversationStatus.Closed,
            _ => throw ApiException.Validation("status", "Допустимые значения: waiting, active, closed."),
        };
    }
}