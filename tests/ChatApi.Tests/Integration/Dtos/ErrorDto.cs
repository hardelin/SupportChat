namespace ChatApi.Tests.Integration;

public sealed record ErrorDto(string Code, string Message, FieldErrorDto[]? Details);