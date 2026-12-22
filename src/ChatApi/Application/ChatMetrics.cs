using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

using ChatApi.Domain;

using Prometheus;

namespace ChatApi.Application;

/// <summary>
///  Метрики приложения для Prometheus: HTTP, бизнес-показатели, SignalR,
///  пул Npgsql и процесс .NET. Используется отдельный реестр, чтобы не
///  экспортировать лишние метрики библиотеки и .NET-адаптеров.
/// </summary>
public sealed class ChatMetrics : IDisposable
{
    public static readonly TimeSpan BusinessWindow = TimeSpan.FromDays(30);

    private const string NpgsqlMeterName = "Npgsql";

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

    private readonly TimeProvider _timeProvider;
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
    private readonly Counter _conversationsCreated;
    private readonly Gauge _signalRConnections;
    private readonly Gauge _onlineOperators;

    private readonly Gauge _npgsqlPoolConnections;
    private readonly Gauge _npgsqlPoolConnectionsMax;
    private readonly Gauge _npgsqlPoolPendingRequests;
    private readonly Counter _npgsqlPoolConnectionTimeouts;
    private readonly MeterListener _npgsqlMeterListener;
    private readonly ConcurrentDictionary<(string Pool, string State), long> _npgsqlConnectionCounts = new();
    private readonly ConcurrentDictionary<string, long> _npgsqlConnectionMax = new();
    private readonly ConcurrentDictionary<string, long> _npgsqlPendingRequests = new();
    private readonly Dictionary<Guid, int> _operatorConnections = new();

    public ChatMetrics(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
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
        _conversationsCreated = factory.CreateCounter(
            "support_chat_conversations_created_total",
            "Количество сохранённых обращений с момента запуска.");
        _signalRConnections = factory.CreateGauge(
            "support_chat_signalr_connections",
            "Активные подключения SignalR к хабу чата.");
        _onlineOperators = factory.CreateGauge(
            "support_chat_operators_online",
            "Уникальные операторы с активным подключением SignalR.");

        _npgsqlPoolConnections = factory.CreateGauge(
            "npgsql_pool_connections",
            "Количество соединений Npgsql в пуле по состояниям.",
            ["state"]);
        _npgsqlPoolConnectionsMax = factory.CreateGauge(
            "npgsql_pool_connections_max",
            "Максимальный размер пула соединений Npgsql.");
        _npgsqlPoolPendingRequests = factory.CreateGauge(
            "npgsql_pool_pending_requests",
            "Запросы, ожидающие свободное соединение в пуле Npgsql.");
        _npgsqlPoolConnectionTimeouts = factory.CreateCounter(
            "npgsql_pool_connection_timeouts_total",
            "Таймауты получения соединения из пула Npgsql.");

        _activeConversations.Set(0);
        _queueLength.Set(0);
        _signalRConnections.Set(0);
        _onlineOperators.Set(0);
        _npgsqlPoolConnections.WithLabels("used").Set(0);
        _npgsqlPoolConnections.WithLabels("idle").Set(0);
        _npgsqlPoolConnectionsMax.Set(0);
        _npgsqlPoolPendingRequests.Set(0);

        // Пока данных нет, необязательные показатели не должны выглядеть как ноль.
        _deflectionRatePercent.Set(double.NaN);
        _averageCsat.Set(double.NaN);
        _ratingSharePercent.Set(double.NaN);
        _averageFirstResponseSeconds.Set(double.NaN);
        _p95FirstResponseSeconds.Set(double.NaN);
        _businessMetricsUpdated.Set(double.NaN);

        _npgsqlMeterListener = new MeterListener
        {
            InstrumentPublished = OnInstrumentPublished,
        };
        _npgsqlMeterListener.SetMeasurementEventCallback<int>(OnIntMeasurement);
        _npgsqlMeterListener.Start();
        registry.AddBeforeCollectCallback(UpdateNpgsqlMetrics);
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

    public void ConversationCreated()
    {
        _conversationsCreated.Inc();
        _activeConversations.Inc();
        _queueLength.Inc();
        MarkBusinessMetricsUpdated();
    }

    public void ConversationTaken()
    {
        _queueLength.Dec();
        MarkBusinessMetricsUpdated();
    }

    public void ConversationClosed(bool wasWaiting)
    {
        _activeConversations.Dec();
        if (wasWaiting)
        {
            _queueLength.Dec();
        }

        MarkBusinessMetricsUpdated();
    }

    public void ConversationRated() => MarkBusinessMetricsUpdated();

    public void ConnectionOpened()
    {
        _signalRConnections.Inc();
        MarkBusinessMetricsUpdated();
    }

    public void ConnectionClosed()
    {
        _signalRConnections.Dec();
        MarkBusinessMetricsUpdated();
    }

    public void OperatorConnected(Guid operatorId)
    {
        lock (_operatorConnections)
        {
            _operatorConnections.TryGetValue(operatorId, out int count);
            _operatorConnections[operatorId] = count + 1;
            _onlineOperators.Set(_operatorConnections.Count);
        }

        MarkBusinessMetricsUpdated();
    }

    public void OperatorDisconnected(Guid operatorId)
    {
        lock (_operatorConnections)
        {
            if (!_operatorConnections.TryGetValue(operatorId, out int count))
            {
                return;
            }

            if (count <= 1)
            {
                _operatorConnections.Remove(operatorId);
            }
            else
            {
                _operatorConnections[operatorId] = count - 1;
            }

            _onlineOperators.Set(_operatorConnections.Count);
        }

        MarkBusinessMetricsUpdated();
    }

    public void SetBusinessMetrics(ProductMetrics metrics)
    {
        _activeConversations.Set(metrics.ActiveConversations);
        _queueLength.Set(metrics.QueueLength);
        SetBusinessAggregates(metrics);
    }

    public void SetBusinessAggregates(ProductMetrics metrics)
    {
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

    public void Dispose() => _npgsqlMeterListener.Dispose();

    private void MarkBusinessMetricsUpdated()
    {
        _businessMetricsUpdated.Set(_timeProvider.GetUtcNow().ToUnixTimeMilliseconds() / 1000.0);
    }

    private void OnInstrumentPublished(Instrument instrument, MeterListener listener)
    {
        if (instrument.Meter.Name != NpgsqlMeterName)
        {
            return;
        }

        if (instrument.Name is
            "db.client.connection.count" or
            "db.client.connection.max" or
            "db.client.connection.npgsql.pending_requests" or
            "db.client.connection.npgsql.timeouts")
        {
            listener.EnableMeasurementEvents(instrument);
        }
    }

    private void OnIntMeasurement(
        Instrument instrument,
        int measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
    {
        string pool = GetTag(tags, "db.client.connection.pool.name") ?? "default";
        switch (instrument.Name)
        {
            case "db.client.connection.count":
                string connectionState = GetTag(tags, "db.client.connection.state") ?? "unknown";
                _npgsqlConnectionCounts[(pool, connectionState)] = measurement;
                break;
            case "db.client.connection.max":
                _npgsqlConnectionMax[pool] = measurement;
                break;
            case "db.client.connection.npgsql.pending_requests":
                _npgsqlPendingRequests.AddOrUpdate(pool, measurement, (_, current) => current + measurement);
                break;
            case "db.client.connection.npgsql.timeouts":
                if (measurement > 0)
                {
                    _npgsqlPoolConnectionTimeouts.Inc(measurement);
                }

                break;
        }
    }

    private void UpdateNpgsqlMetrics()
    {
        _npgsqlMeterListener.RecordObservableInstruments();

        long used = 0;
        long idle = 0;
        foreach (KeyValuePair<(string Pool, string State), long> item in _npgsqlConnectionCounts)
        {
            if (item.Key.State == "used")
            {
                used += item.Value;
            }
            else if (item.Key.State == "idle")
            {
                idle += item.Value;
            }
        }

        _npgsqlPoolConnections.WithLabels("used").Set(used);
        _npgsqlPoolConnections.WithLabels("idle").Set(idle);
        _npgsqlPoolConnectionsMax.Set(SumValues(_npgsqlConnectionMax));
        _npgsqlPoolPendingRequests.Set(Math.Max(0, SumValues(_npgsqlPendingRequests)));
    }

    private static string? GetTag(ReadOnlySpan<KeyValuePair<string, object?>> tags, string key)
    {
        foreach (KeyValuePair<string, object?> tag in tags)
        {
            if (tag.Key == key)
            {
                return tag.Value as string;
            }
        }

        return null;
    }

    private static long SumValues(ConcurrentDictionary<string, long> values)
    {
        long sum = 0;
        foreach (long value in values.Values)
        {
            sum += value;
        }

        return sum;
    }

    private static double ValueOrNaN(double? value) => value ?? double.NaN;
}