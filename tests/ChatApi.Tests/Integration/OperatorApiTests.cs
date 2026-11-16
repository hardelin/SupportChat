using System.Net;

using ChatApi.Application;

using Npgsql;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class OperatorApiTests : ApiTestBase
{
    [Fact]
    public async Task Login_ReturnsSessionAndTokenThatWorksUntilLogout()
    {
        OperatorSessionDto session = await LoginAsync();

        Assert.NotEqual(Guid.Empty, session.SessionId);
        Assert.False(string.IsNullOrWhiteSpace(session.Token));
        Assert.Equal("Анна Петрова", session.Operator.DisplayName);
        Assert.True(session.ExpiresAt > DateTimeOffset.UtcNow);

        using (HttpResponseMessage response = await GetAsync("/v1/conversations", session.Token))
        {
            AssertStatus(response, HttpStatusCode.OK);
        }

        using (HttpResponseMessage response = await SendAsync(
            HttpMethod.Delete,
            $"/v1/operator-sessions/{session.SessionId:D}",
            session.Token))
        {
            AssertStatus(response, HttpStatusCode.NoContent);
        }

        using (HttpResponseMessage response = await GetAsync("/v1/conversations", session.Token))
        {
            AssertStatus(response, HttpStatusCode.Unauthorized);
        }
    }

    [Theory]
    [InlineData("anna.petrova@example.com", "wrong-password", HttpStatusCode.Unauthorized)]
    [InlineData("unknown@example.com", "correct-horse-battery", HttpStatusCode.Unauthorized)]
    [InlineData("not-an-email", "correct-horse-battery", HttpStatusCode.BadRequest)]
    [InlineData("anna.petrova@example.com", "short", HttpStatusCode.BadRequest)]
    public async Task Login_InvalidCredentials_ReturnsError(
        string email,
        string password,
        HttpStatusCode expectedStatus)
    {
        using HttpResponseMessage response = await LoginRawAsync(email, password);

        AssertStatus(response, expectedStatus);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal(
            expectedStatus == HttpStatusCode.BadRequest ? "validation-error" : "unauthorized",
            error.Code);
    }

    [Fact]
    public async Task Operator_CanTakeConversationReplyCloseAndSeeCsat()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Нужна помощь с заказом", "https://shop.example.com/orders");
        OperatorSessionDto session = await LoginAsync();

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "active" }))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            Assert.Equal("active", conversation.Status);
            Assert.Equal(session.Operator.Id, conversation.Operator?.Id);
            Assert.Equal("Анна Петрова", conversation.Operator?.DisplayName);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages",
            session.Token))
        {
            AssertStatus(response, HttpStatusCode.OK);
            MessageListDto messages = await ReadAsync<MessageListDto>(response);
            Assert.Contains(messages.Items, message => message.AuthorType == "system");
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "active" }))
        {
            AssertStatus(response, HttpStatusCode.OK);
        }

        MessageDto reply = await SendMessageAsync(
            created.Conversation.Id,
            session.Token,
            "Проверяю заказ, подождите минуту.");
        Assert.Equal("operator", reply.AuthorType);
        Assert.Equal("Анна Петрова", reply.AuthorName);

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "closed", resolution = "operator" }))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            Assert.Equal("closed", conversation.Status);
            Assert.Equal("operator", conversation.Resolution);
            Assert.NotNull(conversation.ClosedAt);
        }

        using (HttpResponseMessage response = await PutRatingAsync(
            created.Conversation.Id,
            created.VisitorToken,
            score: 5,
            comment: "Быстро помогли"))
        {
            AssertStatus(response, HttpStatusCode.OK);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}",
            session.Token))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            Assert.Equal(5, conversation.Rating?.Score ?? 0);
        }

        using (HttpResponseMessage response = await GetAsync(
            "/v1/conversations?assigned-to-me=true",
            session.Token))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationPageDto page = await ReadAsync<ConversationPageDto>(response);
            Assert.Contains(page.Items, item => item.Id == created.Conversation.Id);
        }
    }

    [Fact]
    public async Task Operator_CannotBreakConversationStateMachine()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Проверка состояний");
        OperatorSessionDto session = await LoginAsync();

        using (HttpResponseMessage response = await SendMessageRawAsync(
            created.Conversation.Id,
            session.Token,
            "Ответ до взятия в работу"))
        {
            AssertStatus(response, HttpStatusCode.Conflict);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "closed", resolution = "knowledge-base" }))
        {
            AssertStatus(response, HttpStatusCode.Forbidden);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "closed", resolution = "unknown" }))
        {
            AssertStatus(response, HttpStatusCode.BadRequest);
            Assert.Equal(
                "resolution",
                Assert.Single((await ReadErrorAsync(response)).Details!).Field);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "waiting" }))
        {
            AssertStatus(response, HttpStatusCode.BadRequest);
            Assert.Equal("status", Assert.Single((await ReadErrorAsync(response)).Details!).Field);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "active" }))
        {
            AssertStatus(response, HttpStatusCode.OK);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "closed", resolution = "unresolved" }))
        {
            AssertStatus(response, HttpStatusCode.OK);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            session.Token,
            new { status = "active" }))
        {
            AssertStatus(response, HttpStatusCode.Conflict);
        }

        using (HttpResponseMessage response = await SendMessageRawAsync(
            created.Conversation.Id,
            session.Token,
            "Сообщение в закрытый диалог"))
        {
            AssertStatus(response, HttpStatusCode.Conflict);
        }
    }

    [Fact]
    public async Task SecondOperator_CannotTakeOrWriteToAssignedConversation()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Диалог для двух операторов");
        OperatorSessionDto first = await LoginAsync();
        string secondEmail = await CreateSecondOperatorAsync();
        OperatorSessionDto second = await LoginAsync(secondEmail, "second-password");

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            first.Token,
            new { status = "active" }))
        {
            AssertStatus(response, HttpStatusCode.OK);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            second.Token,
            new { status = "active" }))
        {
            AssertStatus(response, HttpStatusCode.Conflict);
        }

        using (HttpResponseMessage response = await SendMessageRawAsync(
            created.Conversation.Id,
            second.Token,
            "Чужой оператор"))
        {
            AssertStatus(response, HttpStatusCode.Forbidden);
        }

        using (HttpResponseMessage response = await SendAsync(
            HttpMethod.Delete,
            $"/v1/operator-sessions/{first.SessionId:D}",
            second.Token))
        {
            AssertStatus(response, HttpStatusCode.Forbidden);
        }

        using (HttpResponseMessage response = await SendAsync(
            HttpMethod.Delete,
            $"/v1/operator-sessions/{Guid.NewGuid():D}",
            first.Token))
        {
            AssertStatus(response, HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task InactiveConversation_IsClosedByMaintenanceScenario()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Давно забытый вопрос");
        await MakeConversationInactiveAsync(created.Conversation.Id);

        ChatService chatService = Factory.Resolve<ChatService>();
        int closed = await chatService.CloseInactiveAsync(CancellationToken.None);

        Assert.True(closed >= 1);
        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}",
            created.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            Assert.Equal("closed", conversation.Status);
            Assert.Equal("unresolved", conversation.Resolution);
            Assert.NotNull(conversation.ClosedAt);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages",
            created.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.OK);
            MessageListDto messages = await ReadAsync<MessageListDto>(response);
            Assert.Contains(
                messages.Items,
                message => message.AuthorType == "system"
                    && message.Text.Contains("неактивности", StringComparison.Ordinal));
        }

        int secondRun = await chatService.CloseInactiveAsync(CancellationToken.None);
        Assert.Equal(0, secondRun);
    }

    private static async Task<string> CreateSecondOperatorAsync()
    {
        string email = $"operator-{Guid.NewGuid():N}@example.com";
        string passwordHash = new PasswordHasher().Hash("second-password");
        const string sql = """
            INSERT INTO support_chat.operators (email, password_hash, display_name)
            VALUES (@email, @password_hash, @display_name)
            """;
        await using NpgsqlConnection connection = new(TestSettings.ConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("password_hash", passwordHash);
        command.Parameters.AddWithValue("display_name", "Второй Оператор");
        _ = await command.ExecuteNonQueryAsync(CancellationToken.None);
        return email;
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