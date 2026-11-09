namespace ChatApi.Presentation;

public sealed record OperatorSessionResponse(
    Guid SessionId,
    string Token,
    DateTimeOffset ExpiresAt,
    OperatorRefResponse Operator);