namespace ChatApi.Domain;

/// <summary>
///  Сырые агрегаты из сохранённых данных для внутреннего отчёта по метрикам.
/// </summary>
public sealed record MetricsSnapshot(
    int ActiveConversations,
    int QueueLength,
    int ClosedConversations,
    int KnowledgeBaseConversations,
    int RatedConversations,
    int RatingsCount,
    double? AverageCsat,
    double? AverageFirstResponseSeconds,
    double? P95FirstResponseSeconds);