using System.Net;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class SecurityApiTests : ApiTestBase
{
    [Fact]
    public async Task RegisterOperator_CreatesAccountAndAllowsLogin()
    {
        string email = $"operator-{Guid.NewGuid():N}@example.com";
        const string password = "registration-pass-1";

        using (HttpResponseMessage response = await RegisterRawAsync(email, password, "Новый Оператор"))
        {
            AssertStatus(response, HttpStatusCode.Accepted);

            string body = await response.Content.ReadAsStringAsync();
            Assert.Contains("accepted", body, StringComparison.Ordinal);
        }

        using (HttpResponseMessage login = await LoginRawAsync(email, password))
        {
            AssertStatus(login, HttpStatusCode.Created);
        }
    }

    [Fact]
    public async Task RegisterOperator_DuplicateEmail_ReturnsIdenticalNeutralResponse()
    {
        string email = $"duplicate-{Guid.NewGuid():N}@example.com";

        string firstBody;
        using (HttpResponseMessage first = await RegisterRawAsync(email, "duplicate-pass-1", "Первый"))
        {
            AssertStatus(first, HttpStatusCode.Accepted);
            firstBody = await first.Content.ReadAsStringAsync();
        }

        using HttpResponseMessage second = await RegisterRawAsync(email, "duplicate-pass-2", "Второй");
        AssertStatus(second, HttpStatusCode.Accepted);
        string secondBody = await second.Content.ReadAsStringAsync();

        // Ответ не должен раскрывать, что адрес уже занят.
        Assert.Equal(firstBody, secondBody);
    }

    [Fact]
    public async Task RegisterOperator_InvalidData_ReturnsValidationError()
    {
        using (HttpResponseMessage response = await RegisterRawAsync(
            "not-an-email",
            "valid-password",
            "Оператор"))
        {
            AssertStatus(response, HttpStatusCode.BadRequest);
            Assert.Equal("email", Assert.Single((await ReadErrorAsync(response)).Details!).Field);
        }

        using (HttpResponseMessage response = await RegisterRawAsync(
            "short@example.com",
            "short",
            "Оператор"))
        {
            AssertStatus(response, HttpStatusCode.BadRequest);
            Assert.Equal("password", Assert.Single((await ReadErrorAsync(response)).Details!).Field);
        }

        using (HttpResponseMessage response = await RegisterRawAsync(
            "empty-name@example.com",
            "valid-password",
            "   "))
        {
            AssertStatus(response, HttpStatusCode.BadRequest);
            Assert.Equal("displayName", Assert.Single((await ReadErrorAsync(response)).Details!).Field);
        }
    }

    [Fact]
    public async Task RegisterOperator_RespectsRateLimit()
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            using HttpResponseMessage response = await RegisterRawAsync(
                $"limit-{attempt}-{Guid.NewGuid():N}@example.com",
                "valid-password",
                "Оператор");
            AssertStatus(response, HttpStatusCode.Accepted);
        }

        using HttpResponseMessage limited = await RegisterRawAsync(
            $"limit-4-{Guid.NewGuid():N}@example.com",
            "valid-password",
            "Оператор");
        AssertStatus(limited, HttpStatusCode.TooManyRequests);
        Assert.Equal("rate-limited", (await ReadErrorAsync(limited)).Code);
    }

    [Fact]
    public async Task ApiResponses_HaveSecurityHeadersAndNoStore()
    {
        using HttpResponseMessage response = await GetAsync(
            "/v1/knowledge-base/articles?query=abc");

        AssertStatus(response, HttpStatusCode.Unauthorized);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains(
            "frame-ancestors 'none'",
            response.Headers.GetValues("Content-Security-Policy").Single(),
            StringComparison.Ordinal);
        Assert.Equal("no-store", response.Headers.GetValues("Cache-Control").Single());
    }

    [Fact]
    public async Task HealthResponse_DoesNotLeakServerHeader()
    {
        using HttpResponseMessage response = await GetAsync("/health");

        AssertStatus(response, HttpStatusCode.OK);
        Assert.False(response.Headers.Contains("Server"));
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    private Task<HttpResponseMessage> RegisterRawAsync(
        string email,
        string password,
        string displayName) =>
        SendAsync(HttpMethod.Post, "/v1/operators", body: new { email, password, displayName });
}