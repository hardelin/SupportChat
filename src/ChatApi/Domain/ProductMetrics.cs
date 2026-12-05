namespace ChatApi.Domain;

/// <summary>
///  Метрики продукта из раздела 3.2 PRD для внутреннего отчёта.
/// </summary>
public sealed record ProductMetrics(
    DateTimeOffset PeriodFrom,
    DateTimeOffset PeriodTo,
    int ActiveConversations,
    int QueueLength,
    int ClosedConversations,
    int KnowledgeBaseConversations,
    int RatedConversations,
    int RatingsCount,
    double? DeflectionRatePercent,
    double? AverageCsat,
    double? RatingSharePercent,
    double? AverageFirstResponseSeconds,
    double? P95FirstResponseSeconds,
    DateTimeOffset GeneratedAt)
{
    public static ProductMetrics FromSnapshot(
        DateTimeOffset periodFrom,
        DateTimeOffset periodTo,
        MetricsSnapshot snapshot,
        DateTimeOffset generatedAt)
    {
        return new ProductMetrics(
            periodFrom,
            periodTo,
            snapshot.ActiveConversations,
            snapshot.QueueLength,
            snapshot.ClosedConversations,
            snapshot.KnowledgeBaseConversations,
            snapshot.RatedConversations,
            snapshot.RatingsCount,
            Percent(snapshot.KnowledgeBaseConversations, snapshot.ClosedConversations),
            snapshot.AverageCsat,
            Percent(snapshot.RatedConversations, snapshot.ClosedConversations),
            snapshot.AverageFirstResponseSeconds,
            snapshot.P95FirstResponseSeconds,
            generatedAt);
    }

    private static double? Percent(int part, int total)
    {
        if (total == 0)
        {
            return null;
        }

        return Math.Round(part * 100.0 / total, 2, MidpointRounding.AwayFromZero);
    }
}