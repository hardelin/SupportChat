namespace ChatApi.Domain;

public sealed record ActiveOperatorSession(Guid SessionId, Guid OperatorId, string DisplayName, DateTimeOffset ExpiresAt);