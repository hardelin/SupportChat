using ChatApi.Domain;

namespace ChatApi.Application;

public sealed record ConversationDetails(Conversation Conversation, QueueInfo? Queue);