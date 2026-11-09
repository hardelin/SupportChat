using ChatApi.Domain;

namespace ChatApi.Presentation;

public sealed record ErrorResponse(string Code, string Message, IReadOnlyCollection<FieldError>? Details = null);