namespace ChatApi.Application;

public sealed record CreateConversationResult(ConversationDetails Details, string VisitorToken);