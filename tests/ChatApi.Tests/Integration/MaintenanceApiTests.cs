using System.Net;

using Npgsql;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class MaintenanceApiTests : ApiTestBase
{
    public MaintenanceApiTests()
        : base(new Dictionary<string, string?>
        {
            ["Maintenance:InitialDelaySeconds"] = "1",
            ["Maintenance:IntervalSeconds"] = "1",
        })
    {
    }

    [Fact]
    public async Task InactiveConversation_IsClosedByBackgroundMaintenance()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Давно забытый вопрос");
        await MakeConversationInactiveAsync(created.Conversation.Id);

        ConversationDto conversation = await WaitForClosedAsync(created.Conversation.Id, created.VisitorToken);

        Assert.Equal("closed", conversation.Status);
        Assert.Equal("unresolved", conversation.Resolution);
        Assert.NotNull(conversation.ClosedAt);

        using HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages",
            created.VisitorToken);
        AssertStatus(response, HttpStatusCode.OK);
        MessageListDto messages = await ReadAsync<MessageListDto>(response);
        Assert.Contains(
            messages.Items,
            message => message.AuthorType == "system"
                && message.Text.Contains("неактивности", StringComparison.Ordinal));
    }

    private async Task<ConversationDto> WaitForClosedAsync(Guid conversationId, string visitorToken)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using HttpResponseMessage response = await GetAsync(
                $"/v1/conversations/{conversationId:D}",
                visitorToken);
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            if (conversation.Status == "closed")
            {
                return conversation;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }

        throw new TimeoutException("Фоновая служба не закрыла неактивный диалог за 30 секунд.");
    }

    private static async Task MakeConversationInactiveAsync(Guid conversationId)
    {
        // Триггер trg_conversations_touch возвращает updated_at в now() при любом
        // UPDATE, поэтому на время теста его нужно отключить.
        const string sql = """
            ALTER TABLE support_chat.conversations DISABLE TRIGGER trg_conversations_touch;
            UPDATE support_chat.conversations
            SET created_at = now() - interval '9 days',
                updated_at = now() - interval '8 days'
            WHERE id = @id;
            ALTER TABLE support_chat.conversations ENABLE TRIGGER trg_conversations_touch;
            """;
        await using NpgsqlConnection connection = new(TestSettings.ConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("id", conversationId);
        _ = await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}