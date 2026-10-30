namespace ChatApi;

public sealed record ConversationResponse(
    Guid Id,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    MessagePreviewResponse LastMessage);