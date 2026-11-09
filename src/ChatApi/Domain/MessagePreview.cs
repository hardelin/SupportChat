namespace ChatApi.Domain;

public sealed record MessagePreview(string Text, MessageAuthorType AuthorType, DateTimeOffset CreatedAt);