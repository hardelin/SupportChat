using System.Text;

using ChatApi.Application;
using ChatApi.Domain;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class ChatMetricsTests
{
    [Fact]
    public async Task Export_ContainsBusinessMetricsAndTimestamp()
    {
        ChatMetrics metrics = new();
        DateTimeOffset generatedAt = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        ProductMetrics productMetrics = new(
            generatedAt.AddDays(-30),
            generatedAt,
            2,
            1,
            4,
            3,
            2,
            2,
            75,
            4.5,
            50,
            12.5,
            30,
            generatedAt);

        metrics.SetBusinessMetrics(productMetrics);
        string text = await ExportAsync(metrics);

        Assert.Contains("support_chat_active_conversations 2", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_closed_conversations_30d 4", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_knowledge_base_conversations_30d 3", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_rated_conversations_30d 2", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_ratings_count_30d 2", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_deflection_rate_percent 75", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_average_csat 4.5", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_rating_share_percent 50", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_first_response_average_seconds 12.5", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_first_response_p95_seconds 30", text, StringComparison.Ordinal);
        Assert.Contains(
            "support_chat_business_metrics_updated_timestamp_seconds 1700000000",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WithoutRatings_ReplacesUnknownValuesWithNaN()
    {
        ChatMetrics metrics = new();

        string initial = await ExportAsync(metrics);
        Assert.Contains("support_chat_average_csat NaN", initial, StringComparison.Ordinal);
        Assert.Contains(
            "support_chat_business_metrics_updated_timestamp_seconds NaN",
            initial,
            StringComparison.Ordinal);

        DateTimeOffset generatedAt = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        metrics.SetBusinessMetrics(new ProductMetrics(
            generatedAt.AddDays(-30),
            generatedAt,
            1,
            1,
            0,
            0,
            0,
            0,
            null,
            null,
            null,
            null,
            null,
            generatedAt));
        string text = await ExportAsync(metrics);

        Assert.Contains("support_chat_deflection_rate_percent NaN", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_average_csat NaN", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_rating_share_percent NaN", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_first_response_average_seconds NaN", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_first_response_p95_seconds NaN", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_closed_conversations_30d 0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_ContainsHttpMetricsWithoutControllerOrAction()
    {
        ChatMetrics metrics = new();

        metrics.RequestStarted("GET", "/v1/conversations");
        metrics.RequestFinished("GET", "/v1/conversations", 200, TimeSpan.FromMilliseconds(100));

        string text = await ExportAsync(metrics);

        Assert.Contains(
            "http_requests_total{method=\"GET\",route=\"/v1/conversations\",status=\"200\"} 1",
            text,
            StringComparison.Ordinal);
        Assert.Contains(
            "http_request_duration_seconds_count{method=\"GET\",route=\"/v1/conversations\"} 1",
            text,
            StringComparison.Ordinal);
        Assert.Contains(
            "http_requests_in_progress{method=\"GET\",route=\"/v1/conversations\"} 0",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("controller=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("action=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("http_requests_received_total", text, StringComparison.Ordinal);
        Assert.DoesNotContain("prometheus_net_metric_families", text, StringComparison.Ordinal);
        Assert.Contains("process_start_time_seconds", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StateChanges_UpdateConversationAndSignalRMetrics()
    {
        using ChatMetrics metrics = new();
        Guid firstOperator = Guid.NewGuid();
        Guid secondOperator = Guid.NewGuid();

        metrics.ConversationCreated();
        metrics.ConversationCreated();
        metrics.ConversationTaken();
        metrics.ConversationClosed(wasWaiting: true);
        metrics.ConnectionOpened();
        metrics.ConnectionOpened();
        metrics.OperatorConnected(firstOperator);
        metrics.OperatorConnected(firstOperator);
        metrics.OperatorConnected(secondOperator);

        string text = await ExportAsync(metrics);

        Assert.Contains("support_chat_conversations_created_total 2", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_active_conversations 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 0", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_signalr_connections 2", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_operators_online 2", text, StringComparison.Ordinal);

        metrics.ConnectionClosed();
        metrics.OperatorDisconnected(firstOperator);
        text = await ExportAsync(metrics);

        Assert.Contains("support_chat_signalr_connections 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_operators_online 2", text, StringComparison.Ordinal);

        metrics.ConversationClosed(wasWaiting: false);
        metrics.OperatorDisconnected(firstOperator);
        text = await ExportAsync(metrics);

        Assert.Contains("support_chat_active_conversations 0", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 0", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_operators_online 1", text, StringComparison.Ordinal);

        metrics.OperatorDisconnected(secondOperator);
        metrics.OperatorDisconnected(secondOperator);
        text = await ExportAsync(metrics);

        Assert.Contains("support_chat_operators_online 0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StateChanges_UpdateBusinessMetricsTimestamp()
    {
        FakeTimeProvider timeProvider = new(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000));
        using ChatMetrics metrics = new(timeProvider);

        metrics.ConversationCreated();
        string text = await ExportAsync(metrics);
        Assert.Contains(
            "support_chat_business_metrics_updated_timestamp_seconds 1700000000",
            text,
            StringComparison.Ordinal);

        timeProvider.Advance(TimeSpan.FromSeconds(5));
        metrics.ConversationTaken();
        text = await ExportAsync(metrics);
        Assert.Contains(
            "support_chat_business_metrics_updated_timestamp_seconds 1700000005",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_ContainsNpgsqlPoolMetrics()
    {
        using ChatMetrics metrics = new();

        string text = await ExportAsync(metrics);

        Assert.Contains("npgsql_pool_connections{state=\"idle\"} 0", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_connections{state=\"used\"} 0", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_connections_max 0", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_pending_requests 0", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_connection_timeouts_total 0", text, StringComparison.Ordinal);
    }

    private static async Task<string> ExportAsync(ChatMetrics metrics)
    {
        using MemoryStream stream = new();
        await metrics.Registry.CollectAndExportAsTextAsync(stream, CancellationToken.None);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}