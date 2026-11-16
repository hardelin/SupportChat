namespace ChatApi.Tests.Integration;

public sealed record MessagePreviewDto(string Text, string AuthorType, DateTimeOffset CreatedAt);