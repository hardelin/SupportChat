namespace ChatApi.Domain;

public sealed record IdempotencyRecord(
    byte[] KeyHash,
    Guid? ActorId,
    byte[] RequestHash,
    int ResponseStatus,
    string ResponseBody,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);