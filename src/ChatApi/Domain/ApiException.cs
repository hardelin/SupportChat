namespace ChatApi.Domain;

/// <summary>
///  Ошибка сценария, которую Presentation преобразует в ответ <c>Error</c>.
/// </summary>
public sealed class ApiException : Exception
{
    public ApiException()
        : this(500, "internal-error", "Внутренняя ошибка сервера.")
    {
    }

    public ApiException(string message)
        : this(500, "internal-error", message)
    {
    }

    public ApiException(string message, Exception innerException)
        : base(message, innerException)
    {
        StatusCode = 500;
        Code = "internal-error";
    }

    private ApiException(
        int statusCode,
        string code,
        string message,
        IReadOnlyCollection<FieldError>? details = null,
        int? retryAfterSeconds = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        Details = details;
        RetryAfterSeconds = retryAfterSeconds;
    }

    public int StatusCode { get; }

    public string Code { get; }

    public IReadOnlyCollection<FieldError>? Details { get; }

    public int? RetryAfterSeconds { get; }

    public static ApiException Validation(string field, string issue) =>
        new(400, "validation-error", "Запрос не прошёл валидацию.", new[] { new FieldError(field, issue) });

    public static ApiException Validation(IReadOnlyCollection<FieldError> details) =>
        new(400, "validation-error", "Запрос не прошёл валидацию.", details);

    public static ApiException Unauthorized(string message = "Требуется действующий токен.") =>
        new(401, "unauthorized", message);

    public static ApiException Forbidden(string message = "Недостаточно прав для этого действия.") =>
        new(403, "forbidden", message);

    public static ApiException NotFound(string message = "Ресурс не найден.") =>
        new(404, "not-found", message);

    public static ApiException Conflict(string message) =>
        new(409, "conflict", message);

    public static ApiException RateLimited(int retryAfterSeconds) =>
        new(429, "rate-limited", "Слишком много запросов. Повторите позже.", null, retryAfterSeconds);
}