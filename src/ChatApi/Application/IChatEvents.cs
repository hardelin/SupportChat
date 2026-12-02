using ChatApi.Domain;

namespace ChatApi.Application;

/// <summary>
///  Публикация изменений диалога клиентам через канал с серверными push-сообщениями.
/// </summary>
public interface IChatEvents
{
    Task ConversationChangedAsync(Guid conversationId, CancellationToken cancellationToken);

    Task MessageCreatedAsync(Guid conversationId, Message message, CancellationToken cancellationToken);
}