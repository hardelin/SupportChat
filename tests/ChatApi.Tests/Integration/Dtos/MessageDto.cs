namespace ChatApi.Tests.Integration;

public sealed record MessageDto(
    Guid Id,
    string AuthorType,
    string AuthorName,
    string Text,
    DateTimeOffset CreatedAt);