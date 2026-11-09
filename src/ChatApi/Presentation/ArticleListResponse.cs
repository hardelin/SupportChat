namespace ChatApi.Presentation;

public sealed record ArticleListResponse(IReadOnlyList<ArticleSummaryResponse> Items);