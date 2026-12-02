using ChatApi.Application;
using ChatApi.Domain;

using Microsoft.AspNetCore.SignalR;

namespace ChatApi.Presentation;

/// <summary>
///  Канал доставки обновлений: посетитель подписан на свой диалог,
///  операторы — на общую ленту.
/// </summary>
public sealed class ChatHub(RequestAuthenticator authenticator) : Hub
{
    public const string OperatorsGroup = "operators";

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