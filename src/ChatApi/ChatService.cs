using System.Security.Cryptography;

namespace ChatApi;

public sealed class ChatService(ILogger<ChatService> logger)
{
    private const int MaxTextLength = 4000;
    private const int PreviewLength = 120;

    /// <summary>
    ///  Создаёт диалог с первым сообщением посетителя.
    /// </summary>
    public ConversationCreatedResponse CreateConversation(string? text)
    {
        string messageText = ValidateText(text);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Guid conversationId = Guid.NewGuid();
        string visitorToken = CreateVisitorToken();

        logger.LogInformation("Создан диалог {ConversationId}: {Text}", conversationId, messageText);

        MessagePreviewResponse preview = new(CreatePreview(messageText), "visitor", now);
        ConversationResponse conversation = new(conversationId, "waiting", now, now, preview);

        return new ConversationCreatedResponse(conversation, visitorToken);
    }

    /// <summary>
    ///  Принимает сообщение посетителя. В демо-версии сообщение только пишется в лог.
    /// </summary>
    public MessageResponse ReceiveMessage(Guid conversationId, string? text)
    {
        string messageText = ValidateText(text);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Guid messageId = Guid.NewGuid();

        logger.LogInformation(
            "Диалог {ConversationId}, сообщение {MessageId}: {Text}",
            conversationId,
            messageId,
            messageText);

        return new MessageResponse(messageId, "visitor", "Посетитель", messageText, now);
    }

    private static string ValidateText(string? text)
    {
        string trimmed = text?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Текст сообщения не может быть пустым.");
        }

        if (trimmed.Length > MaxTextLength)
        {
            throw new ArgumentException(
                $"Текст сообщения не может быть длиннее {MaxTextLength} символов.");
        }

        return trimmed;
    }

    private static string CreatePreview(string text) =>
        text.Length <= PreviewLength ? text : string.Concat(text.AsSpan(0, PreviewLength - 1), "…");

    private static string CreateVisitorToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
}