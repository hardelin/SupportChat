namespace ChatApi.Domain;

/// <summary>
///  Позиция в отсортированном списке диалогов для курсорной пагинации.
/// </summary>
public sealed record ConversationCursor(
    int Group,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Guid Id)
{
    public const int WaitingGroup = 0;
    public const int OtherGroup = 1;

    public static ConversationCursor FromConversation(Conversation conversation) =>
        new(
            conversation.Status == ConversationStatus.Waiting ? WaitingGroup : OtherGroup,
            conversation.CreatedAt,
            conversation.UpdatedAt,
            conversation.Id);
}