namespace ChatApi.Tests.Integration;

public sealed record OperatorSessionDto(
    Guid SessionId,
    string Token,
    DateTimeOffset ExpiresAt,
    OperatorRefDto Operator);