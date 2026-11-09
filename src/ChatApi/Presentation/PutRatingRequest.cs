namespace ChatApi.Presentation;

public sealed record PutRatingRequest(int? Score, string? Comment);