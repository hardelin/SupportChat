namespace ChatApi.Presentation;

public sealed record MessageResponse(
    Guid Id,
    string AuthorType,
    string AuthorName,
    string Text,
    DateTimeOffset CreatedAt);