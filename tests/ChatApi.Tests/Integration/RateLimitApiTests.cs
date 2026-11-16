using System.Net;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class RateLimitApiTests : ApiTestBase
{
    [Fact]
    public async Task CreateConversation_AfterFiveRequests_ReturnsRateLimited()
    {
        for (int index = 0; index < 5; index++)
        {
            using HttpResponseMessage response = await CreateConversationRawAsync($"Вопрос {index}");
            AssertStatus(response, HttpStatusCode.Created);
        }

        using HttpResponseMessage limited = await CreateConversationRawAsync("Шестой вопрос");

        AssertStatus(limited, HttpStatusCode.TooManyRequests);
        Assert.True(limited.Headers.Contains("Retry-After"));
        ErrorDto error = await ReadErrorAsync(limited);
        Assert.Equal("rate-limited", error.Code);
    }

    [Fact]
    public async Task Login_AfterTenAttempts_ReturnsRateLimited()
    {
        for (int index = 0; index < 10; index++)
        {
            using HttpResponseMessage response = await LoginRawAsync("unknown@example.com", "wrong-password");
            AssertStatus(response, HttpStatusCode.Unauthorized);
        }

        using HttpResponseMessage limited = await LoginRawAsync("unknown@example.com", "wrong-password");

        AssertStatus(limited, HttpStatusCode.TooManyRequests);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }
}