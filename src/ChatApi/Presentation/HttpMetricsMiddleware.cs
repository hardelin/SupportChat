using System.Diagnostics;

using ChatApi.Application;

using Microsoft.AspNetCore.Routing;

namespace ChatApi.Presentation;

/// <summary>
///  Считает HTTP-метрики по шаблону маршрута, чтобы не плодить метки
///  по идентификаторам и не включать в статистику scraping /metrics.
/// </summary>
public sealed class HttpMetricsMiddleware(RequestDelegate next, ChatMetrics metrics)
{
    private const string UnmatchedRoute = "unmatched";
    private const string FallbackRoutePattern = "{*path:nonfile}";
    private static readonly PathString MetricsPath = new("/metrics");
    private static readonly PathString HealthPath = new("/health");

    public async Task InvokeAsync(HttpContext context)
    {
        if (IsProbe(context.Request.Path))
        {
            await next(context);
            return;
        }

        string method = context.Request.Method;
        string route = GetRoute(context);
        metrics.RequestStarted(method, route);
        long started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            metrics.RequestFinished(method, route, context.Response.StatusCode, Stopwatch.GetElapsedTime(started));
        }
    }

    private static bool IsProbe(PathString path) =>
        path.StartsWithSegments(MetricsPath) || path.Equals(HealthPath, StringComparison.OrdinalIgnoreCase);

    private static string GetRoute(HttpContext context)
    {
        if (context.GetEndpoint() is RouteEndpoint endpoint
            && !string.IsNullOrEmpty(endpoint.RoutePattern.RawText)
            && !string.Equals(endpoint.RoutePattern.RawText, FallbackRoutePattern, StringComparison.Ordinal))
        {
            return endpoint.RoutePattern.RawText;
        }

        return UnmatchedRoute;
    }
}