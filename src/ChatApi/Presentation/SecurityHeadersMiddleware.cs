namespace ChatApi.Presentation;

/// <summary>
///  Защитные заголовки ответа: запрещают встраивание, MIME-sniffing,
///  утечку referer и кеширование приватных ответов API.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            AddHeaders(context);
            return Task.CompletedTask;
        });
        await next(context);
    }

    private static void AddHeaders(HttpContext context)
    {
        IHeaderDictionary headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";

        // API не отдаёт HTML, поэтому разрешать в нём что-либо из внешних источников
        // не требуется. Заголовок страхует от исполнения случайно отданного HTML.
        headers["Content-Security-Policy"] =
            "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

        if (context.Request.IsHttps)
        {
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        }

        if (context.Request.Path.StartsWithSegments("/v1")
            || context.Request.Path.StartsWithSegments("/hubs"))
        {
            headers["Cache-Control"] = "no-store";
        }
    }
}