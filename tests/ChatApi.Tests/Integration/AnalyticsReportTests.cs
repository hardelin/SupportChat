using System.Net;
using System.Text.Json;

using ChatApi.Domain;
using ChatApi.Presentation;

using Npgsql;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class AnalyticsReportTests : ApiTestBase
{
    [Fact]
    public async Task Metrics_AreCalculatedFromStoredConversationsAndRatings()
    {
        await ClearConversationsAsync();
        _ = await CreateConversationAsync("Ждёт оператора");

        ConversationCreatedDto operated = await CreateConversationAsync("Вопрос оператору");
        OperatorSessionDto session = await LoginAsync();
        await TakeAsync(operated.Conversation.Id, session.Token);
        _ = await SendMessageAsync(operated.Conversation.Id, session.Token, "Отвечаю на вопрос");
        await CloseAsync(operated.Conversation.Id, session.Token, "operator");
        await RateAsync(operated.Conversation.Id, operated.VisitorToken, 5);

        ConversationCreatedDto article = await CreateConversationAsync("Помогла статья");
        await CloseAsync(article.Conversation.Id, article.VisitorToken, "knowledge-base");
        await RateAsync(article.Conversation.Id, article.VisitorToken, 3);

        ConversationCreatedDto unresolved = await CreateConversationAsync("Вопрос не решён");
        await CloseAsync(unresolved.Conversation.Id, unresolved.VisitorToken, "unresolved");

        ProductMetrics metrics = await RunReportAsync();

        Assert.Equal(1, metrics.ActiveConversations);
        Assert.Equal(1, metrics.QueueLength);
        Assert.Equal(3, metrics.ClosedConversations);
        Assert.Equal(1, metrics.KnowledgeBaseConversations);
        Assert.Equal(2, metrics.RatedConversations);
        Assert.Equal(2, metrics.RatingsCount);
        Assert.Equal(4.0, metrics.AverageCsat!.Value, 3);
        Assert.Equal(33.33, metrics.DeflectionRatePercent!.Value, 2);
        Assert.Equal(66.67, metrics.RatingSharePercent!.Value, 2);
        Assert.NotNull(metrics.AverageFirstResponseSeconds);
        Assert.NotNull(metrics.P95FirstResponseSeconds);
        Assert.InRange(metrics.AverageFirstResponseSeconds.Value, 0, 60);
        Assert.True(metrics.P95FirstResponseSeconds >= metrics.AverageFirstResponseSeconds);
    }

    [Fact]
    public async Task InternalReport_IsWrittenToJsonFile()
    {
        await ClearConversationsAsync();
        _ = await CreateConversationAsync("Диалог для отчёта");

        string path = Path.Combine(
            Path.GetTempPath(),
            "chatapi-metrics-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            using StringWriter output = new();
            using StringWriter error = new();
            int exitCode = await MetricsReportCommand.RunAsync(
                ["--metrics-report", "--output", path],
                Factory.Services,
                output,
                error,
                CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Equal(string.Empty, error.ToString());
            Assert.True(File.Exists(path));
            ProductMetrics? metrics = JsonSerializer.Deserialize<ProductMetrics>(
                await File.ReadAllTextAsync(path),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(metrics);
            Assert.Equal(1, metrics.ActiveConversations);
            Assert.Equal(1, metrics.QueueLength);
            Assert.Null(metrics.DeflectionRatePercent);
            Assert.Null(metrics.RatingSharePercent);
        }
        finally
        {
            File.Delete(path);
        }

        using HttpResponseMessage response = await GetAsync("/internal/metrics");
        AssertStatus(response, HttpStatusCode.NotFound);
    }

    private async Task<ProductMetrics> RunReportAsync()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = await MetricsReportCommand.RunAsync(
            ["--metrics-report", "--output", "-"],
            Factory.Services,
            output,
            error,
            CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error.ToString());
        ProductMetrics? metrics = JsonSerializer.Deserialize<ProductMetrics>(
            output.ToString(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return Assert.IsType<ProductMetrics>(metrics);
    }

    private async Task TakeAsync(Guid conversationId, string token)
    {
        using HttpResponseMessage response = await PatchConversationAsync(
            conversationId,
            token,
            new { status = "active" });
        AssertStatus(response, HttpStatusCode.OK);
    }

    private async Task CloseAsync(Guid conversationId, string token, string resolution)
    {
        using HttpResponseMessage response = await PatchConversationAsync(
            conversationId,
            token,
            new { status = "closed", resolution });
        AssertStatus(response, HttpStatusCode.OK);
    }

    private async Task RateAsync(Guid conversationId, string token, int score)
    {
        using HttpResponseMessage response = await PutRatingAsync(conversationId, token, score);
        AssertStatus(response, HttpStatusCode.OK);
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