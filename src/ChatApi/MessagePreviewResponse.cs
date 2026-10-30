namespace ChatApi;

public sealed record MessagePreviewResponse(string Text, string AuthorType, DateTimeOffset CreatedAt);