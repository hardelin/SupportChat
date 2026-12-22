using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;

using ChatApi.Application;

using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class MetricsApiTests : ApiTestBase
{
    [Fact]
    public async Task Scrape_ReturnsHttpBusinessAndInfrastructureMetricsWithoutNoise()
    {
        await ResetConversationsAsync();
        _ = await CreateConversationAsync("Диалог для метрик");
        using HttpResponseMessage unknown = await GetAsync("/v1/does-not-exist");
        AssertStatus(unknown, HttpStatusCode.NotFound);

        string text = await WaitForMetricsAsync(
            "http_requests_total{method=\"GET\",route=\"unmatched\",status=\"404\"} 1",
            "маршрут unmatched");

        Assert.Contains(
            "http_requests_total{method=\"POST\",route=\"/v1/conversations\",status=\"201\"} 1",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("{*path:nonfile}", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_conversations_created_total 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_active_conversations 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_operators_online 0", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_signalr_connections 0", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_deflection_rate_percent NaN", text, StringComparison.Ordinal);
        Assert.Contains("process_start_time_seconds", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_connections{state=\"idle\"}", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_connections{state=\"used\"}", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_pending_requests", text, StringComparison.Ordinal);
        Assert.Contains("npgsql_pool_connection_timeouts_total", text, StringComparison.Ordinal);
        AssertPoolMaxIsPositive(text);
        Assert.DoesNotContain("controller=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("action=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("route=\"/metrics\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("route=\"/health\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BusinessMetrics_AreUpdatedAtStateChange()
    {
        await ResetConversationsAsync();
        ConversationCreatedDto created = await CreateConversationAsync("Вопрос для метрик");
        string text = await GetMetricsAsync();

        Assert.Contains("support_chat_conversations_created_total 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_active_conversations 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 1", text, StringComparison.Ordinal);

        OperatorSessionDto session = await LoginAsync();
        using (HttpResponseMessage take = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "active" }))
        {
            AssertStatus(take, HttpStatusCode.OK);
        }

        text = await GetMetricsAsync();
        Assert.Contains("support_chat_active_conversations 1", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 0", text, StringComparison.Ordinal);

        _ = await SendMessageAsync(created.Conversation.Id, session.Token, "Отвечаю на вопрос.");
        text = await GetMetricsAsync();
        Assert.Contains("support_chat_active_conversations 1", text, StringComparison.Ordinal);

        // Показатели первого ответа считаются по закрытым диалогам, поэтому
        // до закрытия остаются NaN и не превращаются в ложный ноль.
        Assert.Contains("support_chat_first_response_average_seconds NaN", text, StringComparison.Ordinal);

        using (HttpResponseMessage close = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "closed", resolution = "operator" }))
        {
            AssertStatus(close, HttpStatusCode.OK);
        }

        text = await GetMetricsAsync();
        Assert.Contains("support_chat_active_conversations 0", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_queue_length 0", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_closed_conversations_30d 1", text, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "support_chat_first_response_average_seconds NaN",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "support_chat_first_response_p95_seconds NaN",
            text,
            StringComparison.Ordinal);

        using (HttpResponseMessage rating = await PutRatingAsync(
            created.Conversation.Id,
            created.VisitorToken,
            score: 5,
            comment: "Быстро помогли"))
        {
            AssertStatus(rating, HttpStatusCode.OK);
        }

        text = await GetMetricsAsync();
        Assert.Contains("support_chat_average_csat 5", text, StringComparison.Ordinal);
        Assert.Contains("support_chat_rating_share_percent 100", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HealthCheck_IsNotRecordedInHttpMetrics()
    {
        await ResetConversationsAsync();
        using HttpResponseMessage health = await GetAsync("/health");
        AssertStatus(health, HttpStatusCode.OK);

        string text = await GetMetricsAsync();
        Assert.Contains("support_chat_active_conversations 0", text, StringComparison.Ordinal);
        Assert.DoesNotContain("route=\"/health\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignalRConnections_UpdateActiveConnectionsAndOperatorsOnline()
    {
        await ResetConversationsAsync();
        ConversationCreatedDto created = await CreateConversationAsync("Диалог для SignalR");
        OperatorSessionDto session = await LoginAsync();
        WebSocketClient client = Factory.Server.CreateWebSocketClient();

        using WebSocket operatorSocket = await ConnectHubAsync(client, session.Token);
        _ = await WaitForMetricsAsync(
            text => text.Contains("support_chat_operators_online 1", StringComparison.Ordinal)
                && text.Contains("support_chat_signalr_connections 1", StringComparison.Ordinal),
            "подключение оператора");

        using (WebSocket visitorSocket = await ConnectHubAsync(client, created.VisitorToken))
        {
            _ = await WaitForMetricsAsync(
                text => text.Contains("support_chat_operators_online 1", StringComparison.Ordinal)
                    && text.Contains("support_chat_signalr_connections 2", StringComparison.Ordinal),
                "подключение посетителя");
            await CloseSocketAsync(visitorSocket);
        }

        _ = await WaitForMetricsAsync(
            text => text.Contains("support_chat_operators_online 1", StringComparison.Ordinal)
                && text.Contains("support_chat_signalr_connections 1", StringComparison.Ordinal),
            "отключение посетителя");

        await CloseSocketAsync(operatorSocket);
        _ = await WaitForMetricsAsync(
            text => text.Contains("support_chat_operators_online 0", StringComparison.Ordinal)
                && text.Contains("support_chat_signalr_connections 0", StringComparison.Ordinal),
            "отключение оператора");
    }

    private async Task ResetConversationsAsync()
    {
        const string sql = "TRUNCATE support_chat.conversations CASCADE;";
        await using NpgsqlConnection connection = new(TestSettings.ConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using NpgsqlCommand command = new(sql, connection);
        _ = await command.ExecuteNonQueryAsync(CancellationToken.None);
        await Factory.Services.GetRequiredService<BusinessMetricsService>()
            .RefreshAllSafelyAsync(CancellationToken.None);
    }

    private async Task<string> GetMetricsAsync()
    {
        using HttpResponseMessage response = await GetAsync("/metrics");
        AssertStatus(response, HttpStatusCode.OK);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<string> WaitForMetricsAsync(string expected, string description) =>
        await WaitForMetricsAsync(
            text => text.Contains(expected, StringComparison.Ordinal),
            description);

    private async Task<string> WaitForMetricsAsync(Func<string, bool> condition, string description)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        string text = string.Empty;
        while (DateTimeOffset.UtcNow < deadline)
        {
            text = await GetMetricsAsync();
            if (condition(text))
            {
                return text;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"Метрика не появилась: {description}");
        return text;
    }

    private static void AssertPoolMaxIsPositive(string text)
    {
        Match match = Regex.Match(
            text,
            @"^npgsql_pool_connections_max ([0-9]+(?:\.[0-9]+)?)$",
            RegexOptions.Multiline);
        Assert.True(match.Success, "Метрика npgsql_pool_connections_max не найдена.");
        double value = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True(value > 0, "Максимальный размер пула Npgsql должен быть положительным.");
    }

    private static async Task<WebSocket> ConnectHubAsync(WebSocketClient client, string token)
    {
        Uri uri = new($"ws://localhost/hubs/chat?access_token={Uri.EscapeDataString(token)}");
        WebSocket socket = await client.ConnectAsync(uri, CancellationToken.None);
        byte[] handshake = Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e");
        await socket.SendAsync(handshake, WebSocketMessageType.Text, true, CancellationToken.None);

        byte[] buffer = new byte[4096];
        WebSocketReceiveResult result = await socket.ReceiveAsync(buffer, CancellationToken.None);
        Assert.Equal(WebSocketMessageType.Text, result.MessageType);
        string response = Encoding.UTF8.GetString(buffer, 0, result.Count);
        Assert.StartsWith("{}", response, StringComparison.Ordinal);
        return socket;
    }

    private static async Task CloseSocketAsync(WebSocket socket)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", timeout.Token);
    }
}