using ChatApi.Domain;

namespace ChatApi.Application;

public sealed record ConversationPage(IReadOnlyList<Conversation> Items, string? NextCursor);