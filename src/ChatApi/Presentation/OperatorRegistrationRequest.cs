namespace ChatApi.Presentation;

public sealed record OperatorRegistrationRequest(string? Email, string? Password, string? DisplayName);