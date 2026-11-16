namespace ChatApi.Tests.Integration;

public sealed record ConversationPageDto(ConversationDto[] Items, string? NextCursor);