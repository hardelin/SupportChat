namespace ChatApi.Tests.Integration;

public sealed record ArticleDto(
    Guid Id,
    string Slug,
    string Title,
    string Summary,
    string Url,
    string Body,
    DateTimeOffset UpdatedAt);