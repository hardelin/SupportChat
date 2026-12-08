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
                && (context.Response.StatusCode is StatusCodes.Status400BadRequest
                    or StatusCodes.Status415UnsupportedMediaType))
            {
                // Минимальные API сами возвращают пустой 400/415 при ошибке
                // привязки тела запроса — приводим ответ к единому формату Error.
                bool unsupportedMediaType =
                    context.Response.StatusCode == StatusCodes.Status415UnsupportedMediaType;
                await WriteErrorAsync(
                    context,
                    context.Response.StatusCode,
                    unsupportedMediaType ? "unsupported-media-type" : "validation-error",
                    unsupportedMediaType
                        ? "Ожидается Content-Type application/json."
                        : "Некорректное тело запроса.",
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