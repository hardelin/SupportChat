using System.Net;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class KnowledgeBaseApiTests : ApiTestBase
{
    [Fact]
    public async Task SearchArticles_ReturnsPublishedSeededArticles()
    {
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=" + Uri.EscapeDataString("пароль"));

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
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=" + Uri.EscapeDataString("код") + "&limit=1");

        AssertStatus(response, HttpStatusCode.OK);
        ArticleListDto articles = await ReadAsync<ArticleListDto>(response);
        Assert.Single(articles.Items);
    }

    [Fact]
    public async Task SearchArticles_WithoutMatches_ReturnsEmptyList()
    {
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=zzzzzzzz");

        AssertStatus(response, HttpStatusCode.OK);
        ArticleListDto articles = await ReadAsync<ArticleListDto>(response);
        Assert.Empty(articles.Items);
    }

    [Theory]
    [InlineData("", "query")]
    [InlineData("?query=a", "query")]
    [InlineData("?query=abc&limit=0", "limit")]
    [InlineData("?query=abc&limit=11", "limit")]
    public async Task SearchArticles_InvalidQuery_ReturnsValidationError(
        string queryString,
        string expectedField)
    {
        using HttpResponseMessage response = await GetAsync("/v1/knowledge-base/articles" + queryString);

        AssertStatus(response, HttpStatusCode.BadRequest);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal("validation-error", error.Code);
        Assert.Equal(expectedField, Assert.Single(error.Details!).Field);
    }

    [Fact]
    public async Task SearchArticles_TooLongQuery_ReturnsValidationError()
    {
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=" + new string('a', 501));

        AssertStatus(response, HttpStatusCode.BadRequest);
        Assert.Equal("query", Assert.Single((await ReadErrorAsync(response)).Details!).Field);
    }

    [Fact]
    public async Task GetArticle_ReturnsMarkdownBody()
    {
        using HttpResponseMessage searchResponse = await GetAsync(
            "/v1/knowledge-base/articles?query=" + Uri.EscapeDataString("пароль"));
        ArticleListDto articles = await ReadAsync<ArticleListDto>(searchResponse);
        ArticleSummaryDto summary = Assert.Single(articles.Items.Take(1));

        using HttpResponseMessage response = await GetAsync(
            $"/v1/knowledge-base/articles/{summary.Id:D}");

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
        using HttpResponseMessage response = await GetAsync(
            $"/v1/knowledge-base/articles/{Guid.NewGuid():D}");

        AssertStatus(response, HttpStatusCode.NotFound);
        Assert.Equal("not-found", (await ReadErrorAsync(response)).Code);
    }
}