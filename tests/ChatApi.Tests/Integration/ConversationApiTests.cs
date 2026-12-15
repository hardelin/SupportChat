using System.Net;

using Npgsql;

using Xunit;

namespace ChatApi.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class ConversationApiTests : ApiTestBase
{
    public static TheoryData<string, string?, string> InvalidConversations => new()
    {
        { string.Empty, null, "text" },
        { "   ", null, "text" },
        { "Вопрос", "not-a-url", "sourceUrl" },
        { "Вопрос", "ftp://example.com/file", "sourceUrl" },
        { new string('а', 4001), null, "text" },
    };

    [Fact]
    public async Task CreateConversation_ReturnsWaitingConversationWithVisitorTokenAndQueue()
    {
        using HttpResponseMessage response = await CreateConversationRawAsync(
            "  Не приходит код подтверждения  ",
            "https://shop.example.com/checkout");

        AssertStatus(response, HttpStatusCode.Created);
        Assert.NotNull(response.Headers.Location);
        ConversationCreatedDto created = await ReadAsync<ConversationCreatedDto>(response);

        Assert.False(string.IsNullOrWhiteSpace(created.VisitorToken));
        Assert.Matches("^[A-Za-z0-9_-]+$", created.VisitorToken);
        Assert.Equal("waiting", created.Conversation.Status);
        Assert.Equal("Не приходит код подтверждения", created.Conversation.LastMessage.Text);
        Assert.Equal("visitor", created.Conversation.LastMessage.AuthorType);
        Assert.NotNull(created.Conversation.Queue);
        Assert.InRange(created.Conversation.Queue.Position, 1, int.MaxValue);
        Assert.InRange(created.Conversation.Queue.EstimatedWaitSeconds, 60, int.MaxValue);
    }

    [Theory]
    [MemberData(nameof(InvalidConversations))]
    public async Task CreateConversation_InvalidInput_ReturnsValidationError(
        string text,
        string? sourceUrl,
        string expectedField)
    {
        using HttpResponseMessage response = await CreateConversationRawAsync(text, sourceUrl);

        AssertStatus(response, HttpStatusCode.BadRequest);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal("validation-error", error.Code);
        FieldErrorDto fieldError = Assert.Single(error.Details!);
        Assert.Equal(expectedField, fieldError.Field);
    }

    [Fact]
    public async Task Visitor_CanReadOwnConversationButNotAnother()
    {
        ConversationCreatedDto first = await CreateConversationAsync("Первый вопрос");
        ConversationCreatedDto second = await CreateConversationAsync("Второй вопрос");

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{first.Conversation.Id:D}",
            first.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            Assert.Equal(first.Conversation.Id, conversation.Id);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{second.Conversation.Id:D}",
            first.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.Forbidden);
            ErrorDto error = await ReadErrorAsync(response);
            Assert.Equal("forbidden", error.Code);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{second.Conversation.Id:D}/messages",
            first.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Visitor_ForeignAndMissingConversationLookTheSame()
    {
        ConversationCreatedDto own = await CreateConversationAsync("Свой диалог");
        ConversationCreatedDto other = await CreateConversationAsync("Чужой диалог");
        Guid missing = Guid.NewGuid();

        (HttpMethod Method, string Suffix, object? Body)[] requests =
        [
            (HttpMethod.Get, string.Empty, null),
            (HttpMethod.Get, "/messages", null),
            (HttpMethod.Post, "/messages", new { text = "Текст" }),
            (HttpMethod.Patch, string.Empty, new { status = "closed", resolution = "unresolved" }),
            (HttpMethod.Put, "/rating", new { score = 5 }),
        ];

        foreach ((HttpMethod method, string suffix, object? body) in requests)
        {
            using HttpResponseMessage foreign = await SendAsync(
                method,
                $"/v1/conversations/{other.Conversation.Id:D}{suffix}",
                own.VisitorToken,
                body);
            using HttpResponseMessage absent = await SendAsync(
                method,
                $"/v1/conversations/{missing:D}{suffix}",
                own.VisitorToken,
                body);

            Assert.Equal(foreign.StatusCode, absent.StatusCode);
            ErrorDto foreignError = await ReadErrorAsync(foreign);
            ErrorDto absentError = await ReadErrorAsync(absent);
            Assert.Equal(foreignError.Code, absentError.Code);
            Assert.Equal(foreignError.Message, absentError.Message);
        }
    }

    [Fact]
    public async Task ProtectedEndpoints_WithoutValidToken_ReturnUnauthorized()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Нужен доступ");

        using (HttpResponseMessage response = await GetAsync($"/v1/conversations/{created.Conversation.Id:D}"))
        {
            AssertStatus(response, HttpStatusCode.Unauthorized);
            Assert.Equal("unauthorized", (await ReadErrorAsync(response)).Code);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}",
            "not-a-valid-token"))
        {
            AssertStatus(response, HttpStatusCode.Unauthorized);
        }

        using (HttpResponseMessage response = await SendAsync(
            HttpMethod.Get,
            $"/v1/conversations/{created.Conversation.Id:D}",
            token: "Basic abc"))
        {
            AssertStatus(response, HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task Messages_CanBeSentAndListedWithAfterPagination()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Начальное сообщение");
        MessageDto second = await SendMessageAsync(created.Conversation.Id, created.VisitorToken, "Второе сообщение");
        MessageDto third = await SendMessageAsync(created.Conversation.Id, created.VisitorToken, "Третье сообщение");

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages",
            created.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.OK);
            MessageListDto messages = await ReadAsync<MessageListDto>(response);
            Assert.Equal(3, messages.Items.Length);
            Assert.Equal("visitor", messages.Items[0].AuthorType);
            Assert.Equal("Посетитель", messages.Items[0].AuthorName);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages?after={second.Id:D}",
            created.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.OK);
            MessageListDto messages = await ReadAsync<MessageListDto>(response);
            MessageDto only = Assert.Single(messages.Items);
            Assert.Equal(third.Id, only.Id);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages?limit=1",
            created.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.OK);
            MessageDto last = Assert.Single((await ReadAsync<MessageListDto>(response)).Items);
            Assert.Equal(third.Id, last.Id);
        }
    }

    [Fact]
    public async Task MessageList_WithoutAfter_ReturnsLatestWindow()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Длинная история");
        await InsertMessagesAsync(created.Conversation.Id, 60);

        using HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages?limit=10",
            created.VisitorToken);

        AssertStatus(response, HttpStatusCode.OK);
        MessageListDto messages = await ReadAsync<MessageListDto>(response);
        Assert.Equal(10, messages.Items.Length);
        Assert.Equal("Сообщение 51", messages.Items[0].Text);
        Assert.Equal("Сообщение 60", messages.Items[9].Text);
    }

    [Theory]
    [InlineData("after=00000000-0000-0000-0000-000000000001", "after")]
    [InlineData("after=not-a-guid", "after")]
    [InlineData("limit=0", "limit")]
    [InlineData("limit=101", "limit")]
    public async Task MessageList_InvalidQuery_ReturnsValidationError(string query, string expectedField)
    {
        ConversationCreatedDto created = await CreateConversationAsync("Проверка запроса");

        using HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}/messages?{query}",
            created.VisitorToken);

        AssertStatus(response, HttpStatusCode.BadRequest);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal(expectedField, Assert.Single(error.Details!).Field);
    }

    [Fact]
    public async Task MessageIdempotency_ReplaysResponseAndRejectsDifferentPayload()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Идемпотентность сообщений");
        string key = NewIdempotencyKey();

        using HttpResponseMessage first = await SendMessageRawAsync(
            created.Conversation.Id,
            created.VisitorToken,
            "Одинаковый текст",
            key);
        AssertStatus(first, HttpStatusCode.Created);
        MessageDto firstMessage = await ReadAsync<MessageDto>(first);

        using HttpResponseMessage replay = await SendMessageRawAsync(
            created.Conversation.Id,
            created.VisitorToken,
            "Одинаковый текст",
            key);
        AssertStatus(replay, HttpStatusCode.Created);
        MessageDto replayMessage = await ReadAsync<MessageDto>(replay);
        Assert.Equal(firstMessage.Id, replayMessage.Id);

        using HttpResponseMessage conflict = await SendMessageRawAsync(
            created.Conversation.Id,
            created.VisitorToken,
            "Другой текст",
            key);
        AssertStatus(conflict, HttpStatusCode.Conflict);
        Assert.Equal("conflict", (await ReadErrorAsync(conflict)).Code);
    }

    [Fact]
    public async Task Visitor_CanCloseConversationAndSubmitCsat()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Хочу закрыть диалог");

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            created.VisitorToken,
            new { status = "active" }))
        {
            AssertStatus(response, HttpStatusCode.Forbidden);
        }

        using (HttpResponseMessage response = await PatchConversationAsync(
            created.Conversation.Id,
            created.VisitorToken,
            new { status = "closed", resolution = "knowledge-base" }))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            Assert.Equal("closed", conversation.Status);
            Assert.Equal("knowledge-base", conversation.Resolution);
            Assert.NotNull(conversation.ClosedAt);
        }

        using (HttpResponseMessage response = await SendMessageRawAsync(
            created.Conversation.Id,
            created.VisitorToken,
            "Сообщение в закрытый диалог"))
        {
            AssertStatus(response, HttpStatusCode.Conflict);
        }

        using (HttpResponseMessage response = await PutRatingAsync(
            created.Conversation.Id,
            created.VisitorToken,
            score: 5,
            comment: "Спасибо"))
        {
            AssertStatus(response, HttpStatusCode.OK);
            RatingDto rating = await ReadAsync<RatingDto>(response);
            Assert.Equal(5, rating.Score);
            Assert.Equal("Спасибо", rating.Comment);
        }

        using (HttpResponseMessage response = await PutRatingAsync(
            created.Conversation.Id,
            created.VisitorToken,
            score: 4))
        {
            AssertStatus(response, HttpStatusCode.OK);
            Assert.Equal(4, (await ReadAsync<RatingDto>(response)).Score);
        }

        using (HttpResponseMessage response = await GetAsync(
            $"/v1/conversations/{created.Conversation.Id:D}",
            created.VisitorToken))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationDto conversation = await ReadAsync<ConversationDto>(response);
            Assert.Equal(4, conversation.Rating?.Score ?? 0);
        }
    }

    [Fact]
    public async Task Rating_RequiresClosedConversationAndValidScore()
    {
        ConversationCreatedDto waiting = await CreateConversationAsync("Ещё не закрыт");

        using (HttpResponseMessage response = await PutRatingAsync(
            waiting.Conversation.Id,
            waiting.VisitorToken,
            score: 5))
        {
            AssertStatus(response, HttpStatusCode.Conflict);
        }

        using (HttpResponseMessage response = await PutRatingAsync(
            waiting.Conversation.Id,
            waiting.VisitorToken,
            score: 0))
        {
            AssertStatus(response, HttpStatusCode.BadRequest);
            Assert.Equal("score", Assert.Single((await ReadErrorAsync(response)).Details!).Field);
        }

        using (HttpResponseMessage response = await PutRatingAsync(
            waiting.Conversation.Id,
            token: null,
            score: 5))
        {
            AssertStatus(response, HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task MessageIdempotency_SameKeyInDifferentConversations_IsScopedByVisitor()
    {
        ConversationCreatedDto first = await CreateConversationAsync("Первый диалог");
        ConversationCreatedDto second = await CreateConversationAsync("Второй диалог");
        string key = NewIdempotencyKey();

        using HttpResponseMessage firstResponse = await SendMessageRawAsync(
            first.Conversation.Id,
            first.VisitorToken,
            "Одинаковый текст",
            key);
        AssertStatus(firstResponse, HttpStatusCode.Created);
        MessageDto firstMessage = await ReadAsync<MessageDto>(firstResponse);

        // Тот же UUID в другом диалоге — это другая область идемпотентности,
        // поэтому чужой сохранённый ответ не возвращается.
        using HttpResponseMessage secondResponse = await SendMessageRawAsync(
            second.Conversation.Id,
            second.VisitorToken,
            "Одинаковый текст",
            key);
        AssertStatus(secondResponse, HttpStatusCode.Created);
        MessageDto secondMessage = await ReadAsync<MessageDto>(secondResponse);

        Assert.NotEqual(firstMessage.Id, secondMessage.Id);
    }

    [Fact]
    public async Task CreateConversation_WithIdempotencyKey_ReplaysAndRejectsDifferentPayload()
    {
        string key = NewIdempotencyKey();
        ConversationCreatedDto first = await CreateConversationAsync("Идемпотентный вопрос", idempotencyKey: key);

        using HttpResponseMessage replay = await CreateConversationRawAsync(
            "Идемпотентный вопрос",
            idempotencyKey: key);
        AssertStatus(replay, HttpStatusCode.Created);
        ConversationCreatedDto replayed = await ReadAsync<ConversationCreatedDto>(replay);
        Assert.Equal(first.Conversation.Id, replayed.Conversation.Id);
        Assert.Equal(first.VisitorToken, replayed.VisitorToken);

        using HttpResponseMessage conflict = await CreateConversationRawAsync(
            "Другой вопрос",
            idempotencyKey: key);
        AssertStatus(conflict, HttpStatusCode.Conflict);

        using HttpResponseMessage invalidKey = await CreateConversationRawAsync(
            "Вопрос",
            idempotencyKey: "not-a-uuid");
        AssertStatus(invalidKey, HttpStatusCode.BadRequest);
        Assert.Equal(
            "Idempotency-Key",
            Assert.Single((await ReadErrorAsync(invalidKey)).Details!).Field);
    }

    [Fact]
    public async Task OperatorList_SupportsFiltersAndCursorPagination()
    {
        ConversationCreatedDto first = await CreateConversationAsync("Первый в списке");
        ConversationCreatedDto second = await CreateConversationAsync("Второй в списке");
        OperatorSessionDto session = await LoginAsync();

        using (HttpResponseMessage response = await GetAsync("/v1/conversations?limit=1", session.Token))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationPageDto page = await ReadAsync<ConversationPageDto>(response);
            Assert.Single(page.Items);
            Assert.NotNull(page.NextCursor);

            using HttpResponseMessage nextResponse = await GetAsync(
                $"/v1/conversations?limit=1&cursor={Uri.EscapeDataString(page.NextCursor!)}",
                session.Token);
            AssertStatus(nextResponse, HttpStatusCode.OK);
            ConversationPageDto nextPage = await ReadAsync<ConversationPageDto>(nextResponse);
            Assert.Single(nextPage.Items);
            Assert.NotEqual(page.Items[0].Id, nextPage.Items[0].Id);
        }

        using (HttpResponseMessage response = await GetAsync(
            "/v1/conversations?status=waiting&assigned-to-me=false",
            session.Token))
        {
            AssertStatus(response, HttpStatusCode.OK);
            ConversationPageDto page = await ReadAsync<ConversationPageDto>(response);
            Assert.Contains(page.Items, item => item.Id == first.Conversation.Id);
            Assert.Contains(page.Items, item => item.Id == second.Conversation.Id);
        }
    }

    [Fact]
    public async Task OperatorList_KeysetPaginationReturnsEachConversationOnce()
    {
        ConversationCreatedDto first = await CreateConversationAsync("Первый для обхода");
        ConversationCreatedDto second = await CreateConversationAsync("Второй для обхода");
        OperatorSessionDto session = await LoginAsync();

        HashSet<Guid> seen = [];
        string? cursor = null;
        int pages = 0;
        do
        {
            string suffix = cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}";
            using HttpResponseMessage response = await GetAsync(
                $"/v1/conversations?limit=3{suffix}",
                session.Token);
            AssertStatus(response, HttpStatusCode.OK);
            ConversationPageDto page = await ReadAsync<ConversationPageDto>(response);
            Assert.True(page.Items.Length <= 3);
            foreach (ConversationDto item in page.Items)
            {
                Assert.True(seen.Add(item.Id), $"Диалог {item.Id} вернулся повторно.");
            }

            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 100);

        Assert.Null(cursor);
        Assert.Contains(first.Conversation.Id, seen);
        Assert.Contains(second.Conversation.Id, seen);
    }

    [Theory]
    [InlineData("status=unknown", "status")]
    [InlineData("limit=0", "limit")]
    [InlineData("limit=101", "limit")]
    [InlineData("assigned-to-me=maybe", "assigned-to-me")]
    [InlineData("cursor=not-base64!", "cursor")]
    public async Task OperatorList_InvalidQuery_ReturnsValidationError(string query, string expectedField)
    {
        OperatorSessionDto session = await LoginAsync();

        using HttpResponseMessage response = await GetAsync($"/v1/conversations?{query}", session.Token);

        AssertStatus(response, HttpStatusCode.BadRequest);
        ErrorDto error = await ReadErrorAsync(response);
        Assert.Equal(expectedField, Assert.Single(error.Details!).Field);
    }

    [Fact]
    public async Task OperatorList_RequiresOperatorToken()
    {
        ConversationCreatedDto created = await CreateConversationAsync("Доступ к очереди");

        using HttpResponseMessage response = await GetAsync("/v1/conversations", created.VisitorToken);

        AssertStatus(response, HttpStatusCode.Forbidden);
        Assert.Equal("forbidden", (await ReadErrorAsync(response)).Code);
    }

    private static async Task InsertMessagesAsync(Guid conversationId, int count)
    {
        const string sql = """
            INSERT INTO support_chat.messages (conversation_id, author_type, author_name, body)
            SELECT @conversation_id, 'visitor', 'Посетитель', 'Сообщение ' || value::text
            FROM generate_series(1, @count) AS value
            """;
        await using NpgsqlConnection connection = new(TestSettings.ConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        command.Parameters.AddWithValue("count", count);
        _ = await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}