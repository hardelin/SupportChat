namespace ChatApi.Presentation;

public sealed record ArticleResponse(
    Guid Id,
    string Slug,
    string Title,
    string Summary,
    string Url,
    string Body,
    DateTimeOffset UpdatedAt);