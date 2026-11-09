namespace ChatApi.Presentation;

public sealed record ArticleSummaryResponse(Guid Id, string Slug, string Title, string Summary, string Url);