namespace ChatApi.Presentation;

public sealed record ConversationPageResponse(
    IReadOnlyList<ConversationResponse> Items,
    string? NextCursor);