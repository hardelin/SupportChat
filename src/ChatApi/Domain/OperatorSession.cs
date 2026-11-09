namespace ChatApi.Domain;

public sealed record OperatorSession(
    Guid SessionId,
    Guid OperatorId,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt);