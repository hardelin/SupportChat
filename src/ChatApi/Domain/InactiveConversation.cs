namespace ChatApi.Domain;

/// <summary>
///  Диалог, который регламентная задача считает неактивным.
/// </summary>
public sealed record InactiveConversation(Guid Id, ConversationStatus Status);