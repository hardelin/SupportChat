using ChatApi.Domain;

using Prometheus;

namespace ChatApi.Application;

/// <summary>
///  Метрики приложения для Prometheus: HTTP, бизнес-показатели и процесс .NET.
///  Используется отдельный реестр, чтобы не экспортировать лишние метрики
///  библиотеки и .NET-адаптеров.
/// </summary>
public sealed class ChatMetrics
{
    public static readonly TimeSpan BusinessWindow = TimeSpan.FromDays(30);

    private static readonly double[] DurationBuckets =
    [
        0.005,
        0.01,
        0.025,
        0.05,
        0.1,
        0.25,
        0.5,
        1,
        2.5,
        5,
        10,
        30,
    ];

    private readonly Counter _requests;
    private readonly Histogram _requestDuration;
    private readonly Gauge _requestsInProgress;

    private readonly Gauge _activeConversations;
    private readonly Gauge _queueLength;
    private readonly Gauge _closedConversations;
    private readonly Gauge _knowledgeBaseConversations;
    private readonly Gauge _ratedConversations;
    private readonly Gauge _ratingsCount;
    private readonly Gauge _deflectionRatePercent;
    private readonly Gauge _averageCsat;
    private readonly Gauge _ratingSharePercent;
    private readonly Gauge _averageFirstResponseSeconds;
    private readonly Gauge _p95FirstResponseSeconds;
    private readonly Gauge _businessMetricsUpdated;

    public ChatMetrics()
    {
        CollectorRegistry registry = Metrics.NewCustomRegistry();
        Registry = registry;
        DotNetStats.Register(registry);

        MetricFactory factory = Metrics.WithCustomRegistry(registry);
        _requests = factory.CreateCounter(
            "http_requests_total",
            "Количество обработанных HTTP-запросов.",
            ["method", "route", "status"]);
        _requestDuration = factory.CreateHistogram(
            "http_request_duration_seconds",
            "Длительность обработки HTTP-запросов в секундах.",
            ["method", "route"],
            new HistogramConfiguration { Buckets = DurationBuckets });
        _requestsInProgress = factory.CreateGauge(
            "http_requests_in_progress",
            "Количество HTTP-запросов в обработке.",
            ["method", "route"]);

        _activeConversations = factory.CreateGauge(
            "support_chat_active_conversations",
            "Диалоги в статусах waiting и active.");
        _queueLength = factory.CreateGauge(
            "support_chat_queue_length",
            "Диалоги, ожидающие оператора.");
        _closedConversations = factory.CreateGauge(
            "support_chat_closed_conversations_30d",
            "Закрытые диалоги за 30 дней.");
        _knowledgeBaseConversations = factory.CreateGauge(
            "support_chat_knowledge_base_conversations_30d",
            "Диалоги, закрытые через базу знаний за 30 дней.");
        _ratedConversations = factory.CreateGauge(
            "support_chat_rated_conversations_30d",
            "Закрытые диалоги с оценкой за 30 дней.");
        _ratingsCount = factory.CreateGauge(
            "support_chat_ratings_count_30d",
            "Оценки, полученные за 30 дней.");
        _deflectionRatePercent = factory.CreateGauge(
            "support_chat_deflection_rate_percent",
            "Доля закрытых через базу знаний диалогов за 30 дней, процент.");
        _averageCsat = factory.CreateGauge(
            "support_chat_average_csat",
            "Средняя оценка CSAT за 30 дней.");
        _ratingSharePercent = factory.CreateGauge(
            "support_chat_rating_share_percent",
            "Доля закрытых диалогов с оценкой за 30 дней, процент.");
        _averageFirstResponseSeconds = factory.CreateGauge(
            "support_chat_first_response_average_seconds",
            "Среднее время первого ответа оператора за 30 дней, секунды.");
        _p95FirstResponseSeconds = factory.CreateGauge(
            "support_chat_first_response_p95_seconds",
            "95-й перцентиль времени первого ответа оператора за 30 дней, секунды.");
        _businessMetricsUpdated = factory.CreateGauge(
            "support_chat_business_metrics_updated_timestamp_seconds",
            "Время последнего успешного обновления бизнес-метрик, Unix-секунды.");

        // Пока данных нет, необязательные показатели не должны выглядеть как ноль.
        _deflectionRatePercent.Set(double.NaN);
        _averageCsat.Set(double.NaN);
        _ratingSharePercent.Set(double.NaN);
        _averageFirstResponseSeconds.Set(double.NaN);
        _p95FirstResponseSeconds.Set(double.NaN);
        _businessMetricsUpdated.Set(double.NaN);
    }

    public CollectorRegistry Registry { get; }

    public void RequestStarted(string method, string route)
    {
        _requestsInProgress.WithLabels(method, route).Inc();
    }

    public void RequestFinished(string method, string route, int statusCode, TimeSpan duration)
    {
        _requestsInProgress.WithLabels(method, route).Dec();
        _requests.WithLabels(method, route, statusCode.ToString(System.Globalization.CultureInfo.InvariantCulture)).Inc();
        _requestDuration.WithLabels(method, route).Observe(duration.TotalSeconds);
    }

    public void SetBusinessMetrics(ProductMetrics metrics)
    {
        _activeConversations.Set(metrics.ActiveConversations);
        _queueLength.Set(metrics.QueueLength);
        _closedConversations.Set(metrics.ClosedConversations);
        _knowledgeBaseConversations.Set(metrics.KnowledgeBaseConversations);
        _ratedConversations.Set(metrics.RatedConversations);
        _ratingsCount.Set(metrics.RatingsCount);
        _deflectionRatePercent.Set(ValueOrNaN(metrics.DeflectionRatePercent));
        _averageCsat.Set(ValueOrNaN(metrics.AverageCsat));
        _ratingSharePercent.Set(ValueOrNaN(metrics.RatingSharePercent));
        _averageFirstResponseSeconds.Set(ValueOrNaN(metrics.AverageFirstResponseSeconds));
        _p95FirstResponseSeconds.Set(ValueOrNaN(metrics.P95FirstResponseSeconds));
        _businessMetricsUpdated.Set(metrics.GeneratedAt.ToUnixTimeMilliseconds() / 1000.0);
    }

    private static double ValueOrNaN(double? value) => value ?? double.NaN;
}