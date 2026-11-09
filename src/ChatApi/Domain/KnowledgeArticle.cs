namespace ChatApi.Domain;

public sealed record KnowledgeArticle(
    Guid Id,
    string Slug,
    string Title,
    string Summary,
    string Url,
    string BodyMarkdown,
    bool IsPublished,
    DateTimeOffset UpdatedAt);