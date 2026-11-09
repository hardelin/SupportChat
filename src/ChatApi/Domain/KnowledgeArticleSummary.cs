namespace ChatApi.Domain;

public sealed record KnowledgeArticleSummary(Guid Id, string Slug, string Title, string Summary, string Url);