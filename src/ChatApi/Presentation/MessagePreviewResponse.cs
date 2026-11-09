namespace ChatApi.Presentation;

public sealed record MessagePreviewResponse(string Text, string AuthorType, DateTimeOffset CreatedAt);