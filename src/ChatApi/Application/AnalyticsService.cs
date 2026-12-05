using ChatApi.Data;
using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Считает метрики продукта из раздела 3.2 PRD по сохранённым данным.
/// </summary>
public sealed class AnalyticsService(
    Database database,
    AnalyticsRepository analytics,
    TimeProvider timeProvider)
{
    public async Task<ProductMetrics> GetMetricsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        if (from >= to)
        {
            throw new ArgumentException("Начало периода должно быть раньше конца.", nameof(from));
        }

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        MetricsSnapshot snapshot = await analytics.GetMetricsAsync(connection, from, to, cancellationToken);
        return ProductMetrics.FromSnapshot(from, to, snapshot, timeProvider.GetUtcNow());
    }
}