namespace ChatApi.Tests.Integration;

public sealed record ConversationCreatedDto(ConversationDto Conversation, string VisitorToken);