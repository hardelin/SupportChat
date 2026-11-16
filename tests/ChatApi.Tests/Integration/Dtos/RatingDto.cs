namespace ChatApi.Tests.Integration;

public sealed record RatingDto(short Score, string? Comment, DateTimeOffset CreatedAt);