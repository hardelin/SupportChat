using ChatApi.Application;
using ChatApi.Domain;

using Microsoft.AspNetCore.SignalR;

namespace ChatApi.Presentation;

/// <summary>
///  Канал доставки обновлений: посетитель подписан на свой диалог,
///  операторы — на общую ленту.
/// </summary>
public sealed class ChatHub(RequestAuthenticator authenticator, ChatMetrics metrics) : Hub
{
    public const string OperatorsGroup = "operators";

    private const string MetricsTrackedKey = "metrics-tracked";

    public static string ConversationGroup(Guid conversationId) =>
        $"conversation:{conversationId:D}";

    public override async Task OnConnectedAsync()
    {
        string? token = Context.GetHttpContext()?.Request.Query["access_token"];
        Actor? actor = await authenticator.AuthenticateTokenAsync(token, Context.ConnectionAborted);
        if (actor is null)
        {
            Context.Abort();
            return;
        }

        Context.Items[nameof(Actor)] = actor;
        string group = actor.VisitorConversationId is { } conversationId
            ? ConversationGroup(conversationId)
            : OperatorsGroup;
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        await base.OnConnectedAsync();

        Context.Items[MetricsTrackedKey] = actor;
        metrics.ConnectionOpened();
        if (actor.Type == ActorType.Operator && actor.OperatorId is { } operatorId)
        {
            metrics.OperatorConnected(operatorId);
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.Remove(MetricsTrackedKey, out object? tracked)
            && tracked is Actor actor
            && actor.Type == ActorType.Operator
            && actor.OperatorId is { } operatorId)
        {
            metrics.OperatorDisconnected(operatorId);
        }

        if (tracked is not null)
        {
            metrics.ConnectionClosed();
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task SubscribeConversation(Guid conversationId)
    {
        if (Context.Items[nameof(Actor)] is not Actor actor)
        {
            throw new HubException("Соединение не авторизовано.");
        }

        if (actor.Type == ActorType.Visitor && actor.VisitorConversationId != conversationId)
        {
            throw new HubException("Нет доступа к этому диалогу.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, ConversationGroup(conversationId));
    }
}