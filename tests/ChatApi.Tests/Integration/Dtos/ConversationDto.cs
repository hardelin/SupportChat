namespace ChatApi.Tests.Integration;

public sealed record ConversationDto(
    Guid Id,
    string Status,
    string? Resolution,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ClosedAt,
    OperatorRefDto? Operator,
    MessagePreviewDto LastMessage,
    QueueInfoDto? Queue,
    RatingDto? Rating);