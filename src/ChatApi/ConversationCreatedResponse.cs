namespace ChatApi;

public sealed record ConversationCreatedResponse(ConversationResponse Conversation, string VisitorToken);