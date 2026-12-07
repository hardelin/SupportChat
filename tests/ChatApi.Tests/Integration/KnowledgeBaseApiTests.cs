using System.Net;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class KnowledgeBaseApiTests : ApiTestBase
{
    public static TheoryData<string, string> InvalidArticleQueries => new()
    {
        { string.Empty, "query" },
        { "?query=a", "query" },
        { "?query=abc&limit=0", "limit" },
        { "?query=abc&limit=11", "limit" },
        { "?query=" + new string('a', 501), "query" },
    };

    [Fact]
    public async Task SearchArticles_ReturnsPublishedSeededArticles()
    {
        OperatorSessionDto session = await LoginAsync();
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=" + Uri.EscapeDataString("пароль"),
            session.Token);

        AssertStatus(response, HttpStatusCode.OK);
        ArticleListDto articles = await ReadAsync<ArticleListDto>(response);
        Assert.NotEmpty(articles.Items);
        Assert.All(articles.Items, article =>
        {
            Assert.NotEqual(Guid.Empty, article.Id);
            Assert.False(string.IsNullOrWhiteSpace(article.Slug));
            Assert.False(string.IsNullOrWhiteSpace(article.Title));
            Assert.StartsWith("https://", article.Url, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task SearchArticles_RespectsLimit()
    {
        OperatorSessionDto session = await LoginAsync();
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=" + Uri.EscapeDataString("код") + "&limit=1",
            session.Token);

        AssertStatus(response, HttpStatusCode.OK);
        ArticleListDto articles = await ReadAsync<ArticleListDto>(response);
        Assert.Single(articles.Items);
    }

    [Fact]
    public async Task SearchArticles_WithoutMatches_ReturnsEmptyList()
    {
        OperatorSessionDto session = await LoginAsync();
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=zzzzzzzz",
            session.Token);

        AssertStatus(response, HttpStatusCode.OK);
        ArticleListDto articles = await ReadAsync<ArticleListDto>(response);
        Assert.Empty(articles.Items);
    }

    [Theory]
    [MemberData(nameof(InvalidArticleQueries))]
    public async Task SearchArticles_InvalidQuery_ReturnsValidationError(
        string queryString,
        string expectedField)
    {
        OperatorSessionDto session = await LoginAsync();
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles" + queryString,
            session.Token);

        AssertStatus(response, HttpStatusCode.BadRequest);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal("validation-error", error.Code);
        Assert.Equal(expectedField, Assert.Single(error.Details!).Field);
    }

    [Fact]
    public async Task GetArticle_ReturnsMarkdownBody()
    {
        OperatorSessionDto session = await LoginAsync();
        using HttpResponseMessage searchResponse = await GetAsync(
            "/v1/knowledge-base/articles?query=" + Uri.EscapeDataString("пароль"),
            session.Token);
        ArticleListDto articles = await ReadAsync<ArticleListDto>(searchResponse);
        ArticleSummaryDto summary = Assert.Single(articles.Items.Take(1));

        using HttpResponseMessage response = await GetAsync(
            $"/v1/knowledge-base/articles/{summary.Id:D}",
            session.Token);

        AssertStatus(response, HttpStatusCode.OK);
        ArticleDto article = await ReadAsync<ArticleDto>(response);
        Assert.Equal(summary.Id, article.Id);
        Assert.Equal(summary.Slug, article.Slug);
        Assert.False(string.IsNullOrWhiteSpace(article.Body));
        Assert.True(article.UpdatedAt > DateTimeOffset.MinValue);
    }

    [Fact]
    public async Task GetArticle_UnknownId_ReturnsNotFound()
    {
        OperatorSessionDto session = await LoginAsync();
        using HttpResponseMessage response = await GetAsync(
            $"/v1/knowledge-base/articles/{Guid.NewGuid():D}",
            session.Token);

        AssertStatus(response, HttpStatusCode.NotFound);
        Assert.Equal("not-found", (await ReadErrorAsync(response)).Code);
    }

    [Fact]
    public async Task KnowledgeBase_WithoutToken_ReturnsUnauthorized()
    {
        using (HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=" + Uri.EscapeDataString("пароль")))
        {
            AssertStatus(response, HttpStatusCode.Unauthorized);
            Assert.Equal("unauthorized", (await ReadErrorAsync(response)).Code);
        }

        using HttpResponseMessage articleResponse = await GetAsync(
            $"/v1/knowledge-base/articles/{Guid.NewGuid():D}");
        AssertStatus(articleResponse, HttpStatusCode.Unauthorized);
    }
}