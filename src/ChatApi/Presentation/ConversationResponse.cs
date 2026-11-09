namespace ChatApi.Presentation;

public sealed record ConversationResponse(
    Guid Id,
    string Status,
    string? Resolution,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ClosedAt,
    OperatorRefResponse? Operator,
    MessagePreviewResponse LastMessage,
    QueueInfoResponse? Queue,
    RatingResponse? Rating);