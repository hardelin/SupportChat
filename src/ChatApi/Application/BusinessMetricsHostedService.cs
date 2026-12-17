using ChatApi.Domain;

using Microsoft.Extensions.Configuration;

namespace ChatApi.Application;

/// <summary>
///  Периодически обновляет бизнес-метрики за последние 30 дней.
/// </summary>
public sealed class BusinessMetricsHostedService(
    AnalyticsService analytics,
    ChatMetrics metrics,
    TimeProvider timeProvider,
    IConfiguration configuration,
    ILogger<BusinessMetricsHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan initialDelay = TimeSpan.FromSeconds(
            Math.Max(0, configuration.GetValue("Monitoring:InitialDelaySeconds", 5)));
        TimeSpan interval = TimeSpan.FromSeconds(
            Math.Max(1, configuration.GetValue("Monitoring:IntervalSeconds", 30)));

        if (!await DelayAsync(initialDelay, stoppingToken))
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await RefreshAsync(stoppingToken);
            if (!await DelayAsync(interval, stoppingToken))
            {
                return;
            }
        }
    }

    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            DateTimeOffset to = timeProvider.GetUtcNow();
            ProductMetrics productMetrics = await analytics.GetMetricsAsync(
                to - ChatMetrics.BusinessWindow,
                to,
                cancellationToken);
            metrics.SetBusinessMetrics(productMetrics);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Не удалось обновить бизнес-метрики.");
        }
    }
}