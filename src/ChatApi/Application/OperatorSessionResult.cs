namespace ChatApi.Application;

public sealed record OperatorSessionResult(
    Guid SessionId,
    string Token,
    DateTimeOffset ExpiresAt,
    Guid OperatorId,
    string DisplayName);