namespace ChatApi.Domain;

public sealed record Operator(
    Guid Id,
    string Email,
    string PasswordHash,
    string DisplayName,
    bool IsActive,
    DateTimeOffset CreatedAt);