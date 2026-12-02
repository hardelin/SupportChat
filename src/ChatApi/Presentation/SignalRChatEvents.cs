using ChatApi.Application;
using ChatApi.Domain;

using Microsoft.AspNetCore.SignalR;

namespace ChatApi.Presentation;

/// <summary>
///  Реализация push-уведомлений поверх SignalR.
/// </summary>
public sealed class SignalRChatEvents(IHubContext<ChatHub> hub) : IChatEvents
{
    public Task ConversationChangedAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        Task clients = hub.Clients
            .Group(ChatHub.ConversationGroup(conversationId))
            .SendAsync("conversationChanged", conversationId, cancellationToken);
        Task operators = hub.Clients
            .Group(ChatHub.OperatorsGroup)
            .SendAsync("conversationChanged", conversationId, cancellationToken);
        return Task.WhenAll(clients, operators);
    }

    public Task MessageCreatedAsync(Guid conversationId, Message message, CancellationToken cancellationToken)
    {
        MessageCreatedEvent payload = new(conversationId, message.ToResponse());

        // Полное сообщение получают только подписчики конкретного диалога:
        // посетитель и оператор, открывший этот диалог. Остальным операторам
        // достаточно события conversationChanged, чтобы обновить список.
        return hub.Clients
            .Group(ChatHub.ConversationGroup(conversationId))
            .SendAsync("messageCreated", payload, cancellationToken);
    }

    private sealed record MessageCreatedEvent(Guid ConversationId, MessageResponse Message);
}