using System.Net;

using Npgsql;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class MetricsApiTests : ApiTestBase
{
    public MetricsApiTests()
        : base(new Dictionary<string, string?>
        {
            ["Monitoring:InitialDelaySeconds"] = "0",
            ["Monitoring:IntervalSeconds"] = "1",
        })
    {
    }

    [Fact]
    public async Task Scrape_ReturnsHttpAndBusinessMetricsWithoutNoise()
    {
        await ClearConversationsAsync();
        _ = await CreateConversationAsync("Диалог для метрик");
        using HttpResponseMessage unknown = await GetAsync("/v1/does-not-exist");
        AssertStatus(unknown, HttpStatusCode.NotFound);

        string text = await WaitForMetricsAsync("support_chat_active_conversations 1");
        text = await WaitForMetricsAsync("route=\"unmatched\"");

        Assert.Contains(
            "http_requests_total{method=\"POST\",route=\"/v1/conversations\",status=\"201\"} 1",
            text,
            StringComparison.Ordinal);
        Assert.Contains(
            "http_requests_total{method=\"GET\",route=\"unmatched\",status=\"404\"} 1",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("{*path:nonfile}", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_deflection_rate_percent NaN", text, StringComparison.Ordinal);
        Assert.Contains("process_start_time_seconds", text, StringComparison.Ordinal);
        Assert.DoesNotContain("controller=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("action=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("route=\"/metrics\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("route=\"/health\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HealthCheck_IsNotRecordedInHttpMetrics()
    {
        using HttpResponseMessage health = await GetAsync("/health");
        AssertStatus(health, HttpStatusCode.OK);

        string text = await WaitForMetricsAsync("support_chat_active_conversations");
        Assert.DoesNotContain("route=\"/health\"", text, StringComparison.Ordinal);
    }

    private async Task<string> WaitForMetricsAsync(string expected)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        string text = string.Empty;
        while (DateTimeOffset.UtcNow < deadline)
        {
            using HttpResponseMessage response = await GetAsync("/metrics");
            AssertStatus(response, HttpStatusCode.OK);
            Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
            text = await response.Content.ReadAsStringAsync();
            if (text.Contains(expected, StringComparison.Ordinal))
            {
                return text;
            }

            await Task.Delay(200);
        }

        Assert.Fail($"Метрика не появилась: {expected}");
        return text;
    }

    private static async Task ClearConversationsAsync()
    {
        const string sql = "TRUNCATE support_chat.conversations CASCADE;";
        await using NpgsqlConnection connection = new(TestSettings.ConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using NpgsqlCommand command = new(sql, connection);
        _ = await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}