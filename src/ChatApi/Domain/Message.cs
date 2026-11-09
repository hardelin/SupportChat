namespace ChatApi.Domain;

public sealed record Message(
    Guid Id,
    Guid ConversationId,
    MessageAuthorType AuthorType,
    string AuthorName,
    Guid? AuthorOperatorId,
    string Text,
    long MessageNo,
    DateTimeOffset CreatedAt);