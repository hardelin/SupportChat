using ChatApi.Domain;

using Microsoft.AspNetCore.Http.Json;

namespace ChatApi.Presentation;

/// <summary>
///  Преобразует исключения в единый формат ошибки API.
/// </summary>
public sealed class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            // Минимальные API отбрасывают запрос с неподдерживаемым Content-Type
            // ещё на маршрутизации: endpoint не совпадает по AcceptsMetadata,
            // и запрос уходит в fallback с 404. Поэтому Content-Type проверяется
            // до вызова маршрутизации, чтобы вернуть корректный 415.
            if (HasUnsupportedContentType(context.Request))
            {
                await WriteErrorAsync(
                    context,
                    StatusCodes.Status415UnsupportedMediaType,
                    "unsupported-media-type",
                    "Ожидается Content-Type application/json.",
                    null,
                    null);
                return;
            }

            await next(context);
            int statusCode = context.Response.StatusCode;
            if (statusCode is StatusCodes.Status401Unauthorized
                or StatusCodes.Status403Forbidden
                or StatusCodes.Status429TooManyRequests)
            {
                logger.LogWarning(
                    "Security event: request {Method} {Path} rejected with {StatusCode} from {ClientIp}.",
                    context.Request.Method,
                    context.Request.Path,
                    statusCode,
                    context.Connection.RemoteIpAddress);
            }

            if (!context.Response.HasStarted
                && context.Response.ContentLength is null or 0
                && context.Response.StatusCode == StatusCodes.Status400BadRequest)
            {
                // Минимальные API сами возвращают пустой 400 при ошибке привязки
                // тела запроса — приводим ответ к единому формату Error.
                await WriteErrorAsync(
                    context,
                    400,
                    "validation-error",
                    "Некорректное тело запроса.",
                    null,
                    null);
            }
        }
        catch (ApiException exception)
        {
            await WriteErrorAsync(context, exception.StatusCode, exception.Code, exception.Message, exception.Details, exception.RetryAfterSeconds);
        }
        catch (BadHttpRequestException exception)
        {
            if (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                await WriteErrorAsync(
                    context,
                    StatusCodes.Status413PayloadTooLarge,
                    "payload-too-large",
                    "Тело запроса слишком велико.",
                    null,
                    null);
                return;
            }

            logger.LogDebug(exception, "Некорректный HTTP-запрос.");
            await WriteErrorAsync(
                context,
                400,
                "validation-error",
                "Некорректное тело запроса.",
                null,
                null);
        }
        catch (OperationCanceledException exception) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation(
                exception,
                "Запрос {Method} {Path} отменён клиентом.",
                context.Request.Method,
                context.Request.Path);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Необработанная ошибка запроса {Path}.", context.Request.Path);
            if (context.Response.HasStarted)
            {
                throw;
            }

            await WriteErrorAsync(
                context,
                500,
                "internal-error",
                "Внутренняя ошибка сервера.",
                null,
                null);
        }
    }

    // Тело JSON ожидают только методы записи API. Запрос без тела (например,
    // POST без Content-Length) не считается ошибкой Content-Type и доходит
    // до обработчика, который вернёт ошибку валидации.
    private static bool HasUnsupportedContentType(HttpRequest request) =>
        request.Method is "POST" or "PUT" or "PATCH"
        && request.Path.StartsWithSegments("/v1")
        && (request.ContentLength is > 0 || request.Headers.TransferEncoding.Count > 0)
        && !request.HasJsonContentType();

    private async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        string code,
        string message,
        IReadOnlyCollection<FieldError>? details,
        int? retryAfterSeconds)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        if (statusCode is StatusCodes.Status401Unauthorized
            or StatusCodes.Status403Forbidden
            or StatusCodes.Status429TooManyRequests)
        {
            // Неуспешная аутентификация, отказ в доступе и срабатывание лимита —
            // события безопасности, по которым нужен журнал для разбора инцидентов.
            logger.LogWarning(
                "Security event: request {Method} {Path} rejected with {StatusCode} from {ClientIp}.",
                context.Request.Method,
                context.Request.Path,
                statusCode,
                context.Connection.RemoteIpAddress);
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        if (retryAfterSeconds is not null)
        {
            context.Response.Headers.RetryAfter = retryAfterSeconds.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        ErrorResponse body = new(code, message, details);
        await context.Response.WriteAsJsonAsync(body);
    }
}