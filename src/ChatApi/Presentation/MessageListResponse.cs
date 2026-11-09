namespace ChatApi.Presentation;

public sealed record MessageListResponse(IReadOnlyList<MessageResponse> Items);