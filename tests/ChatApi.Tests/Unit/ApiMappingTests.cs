using ChatApi.Application;
using ChatApi.Domain;
using ChatApi.Presentation;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class ApiMappingTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 30, 10, 15, 0, TimeSpan.Zero);

    [Fact]
    public void ConversationDetails_MapsAllFields()
    {
        Guid operatorId = Guid.NewGuid();
        Conversation conversation = CreateConversation(
            ConversationStatus.Active,
            ResolutionType.Operator,
            operatorId,
            "Анна Петрова",
            new MessagePreview("Здравствуйте", MessageAuthorType.Operator, Now),
            new Rating(Guid.NewGuid(), 5, "Спасибо", Now));
        ConversationDetails details = new(conversation, new QueueInfo(2, 180));

        ConversationResponse response = details.ToResponse();

        Assert.Equal(conversation.Id, response.Id);
        Assert.Equal("active", response.Status);
        Assert.Equal("operator", response.Resolution);
        Assert.Equal(operatorId, response.Operator?.Id);
        Assert.Equal("Анна Петрова", response.Operator?.DisplayName);
        Assert.Equal("Здравствуйте", response.LastMessage.Text);
        Assert.Equal("operator", response.LastMessage.AuthorType);
        Assert.Equal(2, response.Queue?.Position);
        Assert.Equal(180, response.Queue?.EstimatedWaitSeconds);
        Assert.Equal(5, response.Rating?.Score);
        Assert.Equal("Спасибо", response.Rating?.Comment);
    }

    [Fact]
    public void Conversation_MapsWithoutOptionalFields()
    {
        Conversation conversation = CreateConversation(
            ConversationStatus.Waiting,
            null,
            null,
            null,
            new MessagePreview("Вопрос", MessageAuthorType.Visitor, Now),
            null);

        ConversationResponse response = conversation.ToResponse();

        Assert.Null(response.Resolution);
        Assert.Null(response.Operator);
        Assert.Null(response.Queue);
        Assert.Null(response.Rating);
        Assert.Null(response.ClosedAt);
    }

    [Fact]
    public void ConversationWithoutLastMessage_Throws()
    {
        Conversation conversation = CreateConversation(
            ConversationStatus.Waiting,
            null,
            null,
            null,
            null,
            null);

        Assert.Throws<InvalidOperationException>(() => conversation.ToResponse());
    }

    [Fact]
    public void Message_MapsToResponse()
    {
        Guid id = Guid.NewGuid();
        Guid conversationId = Guid.NewGuid();
        Message message = new(id, conversationId, MessageAuthorType.System, "Система", null, "Текст", 7, Now);

        MessageResponse response = message.ToResponse();

        Assert.Equal(id, response.Id);
        Assert.Equal("system", response.AuthorType);
        Assert.Equal("Система", response.AuthorName);
        Assert.Equal("Текст", response.Text);
        Assert.Equal(Now, response.CreatedAt);
    }

    [Fact]
    public void KnowledgeArticle_MapsToResponse()
    {
        Guid id = Guid.NewGuid();
        KnowledgeArticle article = new(
            id,
            "reset-password",
            "Как восстановить пароль",
            "Инструкция",
            "https://shop.example.com/help/reset-password",
            "# Текст",
            true,
            Now);

        ArticleResponse response = article.ToResponse();

        Assert.Equal(id, response.Id);
        Assert.Equal("reset-password", response.Slug);
        Assert.Equal("# Текст", response.Body);
        Assert.Equal(Now, response.UpdatedAt);
    }

    [Fact]
    public void KnowledgeArticleSummary_MapsToResponse()
    {
        Guid id = Guid.NewGuid();
        KnowledgeArticleSummary article = new(id, "reset-password", "Заголовок", "Кратко", "https://example.com");

        ArticleSummaryResponse response = article.ToResponse();

        Assert.Equal(id, response.Id);
        Assert.Equal("reset-password", response.Slug);
        Assert.Equal("Заголовок", response.Title);
    }

    [Fact]
    public void OperatorSession_MapsToResponse()
    {
        Guid sessionId = Guid.NewGuid();
        Guid operatorId = Guid.NewGuid();
        OperatorSessionResult session = new(sessionId, "token", Now, operatorId, "Анна Петрова");

        OperatorSessionResponse response = session.ToResponse();

        Assert.Equal(sessionId, response.SessionId);
        Assert.Equal("token", response.Token);
        Assert.Equal(operatorId, response.Operator.Id);
        Assert.Equal("Анна Петрова", response.Operator.DisplayName);
    }

    private static Conversation CreateConversation(
        ConversationStatus status,
        ResolutionType? resolution,
        Guid? operatorId,
        string? operatorName,
        MessagePreview? lastMessage,
        Rating? rating) =>
        new(
            Guid.NewGuid(),
            status,
            resolution,
            operatorId,
            operatorName,
            "https://shop.example.com/checkout",
            Now,
            Now,
            status == ConversationStatus.Closed ? Now : null,
            lastMessage,
            rating);
}