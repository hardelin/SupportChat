using ChatApi.Application;
using ChatApi.Domain;

namespace ChatApi.Presentation;

/// <summary>
///  Преобразование доменных объектов в DTO API.
/// </summary>
public static class ApiMapping
{
    public static ConversationResponse ToResponse(this ConversationDetails details)
    {
        Conversation conversation = details.Conversation;
        return new ConversationResponse(
            conversation.Id,
            conversation.Status.ToDb(),
            conversation.Resolution?.ToDb(),
            conversation.CreatedAt,
            conversation.UpdatedAt,
            conversation.ClosedAt,
            ToOperatorRef(conversation),
            ToPreview(conversation),
            details.Queue is null
                ? null
                : new QueueInfoResponse(details.Queue.Position, details.Queue.EstimatedWaitSeconds),
            ToRating(conversation.Rating));
    }

    public static ConversationResponse ToResponse(this Conversation conversation) =>
        new ConversationDetails(conversation, null).ToResponse();

    public static MessageResponse ToResponse(this Message message) =>
        new(
            message.Id,
            message.AuthorType.ToDb(),
            message.AuthorName,
            message.Text,
            message.CreatedAt);

    public static ArticleSummaryResponse ToResponse(this KnowledgeArticleSummary article) =>
        new(article.Id, article.Slug, article.Title, article.Summary, article.Url);

    public static ArticleResponse ToResponse(this KnowledgeArticle article) =>
        new(
            article.Id,
            article.Slug,
            article.Title,
            article.Summary,
            article.Url,
            article.BodyMarkdown,
            article.UpdatedAt);

    public static OperatorSessionResponse ToResponse(this OperatorSessionResult session) =>
        new(
            session.SessionId,
            session.Token,
            session.ExpiresAt,
            new OperatorRefResponse(session.OperatorId, session.DisplayName));

    private static OperatorRefResponse? ToOperatorRef(Conversation conversation) =>
        conversation.AssignedOperatorId is { } operatorId && conversation.AssignedOperatorName is { } name
            ? new OperatorRefResponse(operatorId, name)
            : null;

    private static MessagePreviewResponse ToPreview(Conversation conversation)
    {
        MessagePreview preview = conversation.LastMessage
            ?? throw new InvalidOperationException("У диалога отсутствует последнее сообщение.");
        return new MessagePreviewResponse(preview.Text, preview.AuthorType.ToDb(), preview.CreatedAt);
    }

    private static RatingResponse? ToRating(Rating? rating) =>
        rating is null ? null : new RatingResponse(rating.Score, rating.Comment, rating.CreatedAt);
}