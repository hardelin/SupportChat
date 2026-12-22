using ChatApi.Domain;

namespace ChatApi.Application;

/// <summary>
///  Пересчитывает агрегаты бизнес-метрик за 30 дней в точках изменения
///  состояния: при закрытии диалога, оценке и первом ответе оператора.
/// </summary>
public sealed class BusinessMetricsService(
    AnalyticsService analytics,
    ChatMetrics metrics,
    TimeProvider timeProvider,
    ILogger<BusinessMetricsService> logger)
{
    public Task RefreshAllSafelyAsync(CancellationToken cancellationToken) =>
        RefreshAsync(metrics.SetBusinessMetrics, cancellationToken);

    public Task RefreshAggregatesSafelyAsync(CancellationToken cancellationToken) =>
        RefreshAsync(metrics.SetBusinessAggregates, cancellationToken);

    private async Task RefreshAsync(Action<ProductMetrics> apply, CancellationToken cancellationToken)
    {
        try
        {
            DateTimeOffset to = timeProvider.GetUtcNow();
            ProductMetrics productMetrics = await analytics.GetMetricsAsync(
                to - ChatMetrics.BusinessWindow,
                to,
                cancellationToken);
            apply(productMetrics);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Остановка приложения или отмена запроса: метрики обновятся
            // при следующем изменении состояния.
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Ошибка пересчёта не должна ломать основную операцию.
            logger.LogError(exception, "Не удалось обновить бизнес-метрики.");
        }
    }
}