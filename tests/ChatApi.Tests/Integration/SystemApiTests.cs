using System.Net;
using System.Net.Http.Headers;
using System.Text;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class SystemApiTests : ApiTestBase
{
    [Fact]
    public async Task UnknownRoute_ReturnsUnifiedNotFoundError()
    {
        using HttpResponseMessage response = await GetAsync("/v1/does-not-exist");

        AssertStatus(response, HttpStatusCode.NotFound);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal("not-found", error.Code);
    }

    [Fact]
    public async Task MalformedJson_ReturnsValidationError()
    {
        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Post,
            "/v1/conversations",
            rawJson: "{");

        AssertStatus(response, HttpStatusCode.BadRequest);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal("validation-error", error.Code);
    }

    [Fact]
    public async Task UnsupportedContentType_ReturnsUnifiedError()
    {
        using StringContent content = new("{}", Encoding.UTF8, "text/plain");
        using HttpRequestMessage request = new(HttpMethod.Post, "/v1/conversations")
        {
            Content = content,
        };
        using HttpResponseMessage response = await Client.SendAsync(request, CancellationToken.None);

        AssertStatus(response, HttpStatusCode.UnsupportedMediaType);
        Assert.Equal("unsupported-media-type", (await ReadErrorAsync(response)).Code);
    }

    [Fact]
    public async Task EmptyJsonObject_ReturnsValidationErrorForTextField()
    {
        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Post,
            "/v1/conversations",
            rawJson: "{}");

        AssertStatus(response, HttpStatusCode.BadRequest);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal("text", Assert.Single(error.Details!).Field);
    }

    [Fact]
    public async Task NonBearerAuthorizationHeader_ReturnsUnauthorized()
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "/v1/conversations");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", "dXNlcjpwYXNz");
        using HttpResponseMessage response = await Client.SendAsync(request, CancellationToken.None);

        AssertStatus(response, HttpStatusCode.Unauthorized);
        Assert.Equal("unauthorized", (await ReadErrorAsync(response)).Code);
    }

    [Fact]
    public async Task EmptyBearerToken_ReturnsUnauthorized()
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "/v1/conversations");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer ");
        using HttpResponseMessage response = await Client.SendAsync(request, CancellationToken.None);

        AssertStatus(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Health_ReturnsOkWhenDatabaseIsAvailable()
    {
        using HttpResponseMessage response = await GetAsync("/health");

        AssertStatus(response, HttpStatusCode.OK);
        Assert.Contains("\"status\":\"ok\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task InvalidJsonValueForTextField_ReturnsValidationError()
    {
        using HttpResponseMessage response = await SendAsync(
            HttpMethod.Post,
            "/v1/conversations",
            rawJson: """{"text": 42}""");

        AssertStatus(response, HttpStatusCode.BadRequest);
        Assert.Equal("validation-error", (await ReadErrorAsync(response)).Code);
    }
}