namespace ChatApi.Domain;

public sealed record Rating(Guid ConversationId, short Score, string? Comment, DateTimeOffset CreatedAt);