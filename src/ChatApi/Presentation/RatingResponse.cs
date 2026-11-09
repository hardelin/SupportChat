namespace ChatApi.Presentation;

public sealed record RatingResponse(int Score, string? Comment, DateTimeOffset CreatedAt);