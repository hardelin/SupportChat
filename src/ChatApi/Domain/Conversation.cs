namespace ChatApi.Domain;

public sealed record Conversation(
    Guid Id,
    ConversationStatus Status,
    ResolutionType? Resolution,
    Guid? AssignedOperatorId,
    string? AssignedOperatorName,
    string? SourceUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ClosedAt,
    MessagePreview? LastMessage,
    Rating? Rating);