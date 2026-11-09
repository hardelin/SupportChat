namespace ChatApi.Presentation;

public sealed record ConversationCreatedResponse(ConversationResponse Conversation, string VisitorToken);