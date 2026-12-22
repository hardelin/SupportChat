# Мониторинг

Документ описывает мониторинг лабораторной 7: метрики бэкенда, PostgreSQL,
пула Npgsql, Prometheus, Grafana и дашборд для инцидентов и стресс-тестов.

## Состав и доступ

* `backend` отдаёт `GET /metrics` в текстовом формате Prometheus только внутри
  сети compose; nginx-gateway на `/metrics` возвращает `404`.
* `prometheus` (`prom/prometheus:v3.17.0`) собирает метрики `backend:8080`,
  `cadvisor:8080` и `postgres_exporter:9187` каждые 15 секунд. Интерфейс —
  только на loopback: `http://127.0.0.1:9090`. Хранение — 15 дней или 256 МБ.
* `grafana` (`grafana/grafana:13.4.0`) доступна только на loopback:
  `http://localhost:3000`. Логин и пароль — `GRAFANA_ADMIN_USER` и
  `GRAFANA_ADMIN_PASSWORD` из `.env`; пароль генерирует
  `scripts/generate-secrets.*`. Регистрация и анонимный вход отключены.
* `postgres_exporter` (`quay.io/prometheuscommunity/postgres-exporter:v0.18.1`)
  подключается к `postgres:5432` с учётными данными из `POSTGRES_*`. Порт на
  хост не публикуется. Prometheus оставляет только метрики состояния сервера:
  `pg_up`, `pg_exporter_last_scrape_error`, `pg_settings_max_connections`,
  `pg_stat_database_numbackends`, `pg_stat_database_xact_rollback`,
  `pg_stat_database_deadlocks` и `pg_stat_activity_count`.
* `cadvisor` (`ghcr.io/google/cadvisor:v0.61.1`) отдаёт ресурсы контейнеров
  внутри compose; порт на хост не публикуется. Он запускается со стандартными
  монтированиями хоста только для чтения (`/` как `/rootfs`, `/var/run`,
  `/sys`, `/var/lib/docker`, `/dev/disk` и сокет containerd), а healthcheck
  обращается к `http://127.0.0.1:8080/metrics`. Prometheus оставляет метрики
  CPU, памяти, лимитов и CFS throttling для всех контейнеров `support-chat-*`,
  имена берёт из метки `name`.

Дашборды и источник данных Grafana описаны кодом в
`deploy/monitoring/grafana/provisioning` и `deploy/monitoring/grafana/dashboards`,
поэтому изменения UI не сохраняются и воспроизводятся при перезапуске.

## Метрики

Отдельный `CollectorRegistry` создаётся на экземпляр приложения. В него
попадают только нужные семейства: стандартные debug-метрики библиотеки,
EventCounters и Meters подавлены, а HTTP-метрики считаются по шаблону
маршрута без меток `controller`/`action`. Служебные запросы `/metrics` и
`/health` в HTTP-статистику не входят.

### HTTP

| Метрика | Тип | Метки |
| --- | --- | --- |
| `http_requests_total` | counter | `method`, `route`, `status` |
| `http_request_duration_seconds` | histogram | `method`, `route` |
| `http_requests_in_progress` | gauge | `method`, `route` |

Для неизвестных маршрутов используется `route="unmatched"`, поэтому число
серий ограничено набором эндпоинтов и не растёт от количества диалогов.

### Бизнес-метрики и SignalR

Бизнес-метрики продукта из раздела 3.2 PRD меняются в точках изменения
состояния, а не периодическим пересчётом. Создание обращения увеличивает
`support_chat_conversations_created_total`, активные диалоги и очередь;
взятие диалога уменьшает очередь; закрытие уменьшает активные диалоги (и
очередь, если диалог был в ожидании). Агрегаты за 30 дней пересчитываются
через `AnalyticsService` при закрытии диалога, оценке и первом ответе
оператора. При старте приложения значения один раз загружаются из БД, чтобы
не потерять уже существующие диалоги. Если оценок или закрытых диалогов нет,
необязательные значения отдаются как `NaN`, а не как ложный ноль. При ошибке
БД последние значения сохраняются, а возраст данных виден по метке времени.

Подключения SignalR считаются в `ChatHub.OnConnectedAsync` и
`OnDisconnectedAsync` после успешной авторизации: общее число подключений и
число уникальных операторов на линии.

| Метрика | Тип | Смысл |
| --- | --- | --- |
| `support_chat_conversations_created_total` | counter | сохранённые обращения с момента запуска |
| `support_chat_active_conversations` | gauge | диалоги в статусах `waiting` и `active` |
| `support_chat_queue_length` | gauge | диалоги в очереди (`waiting`) |
| `support_chat_signalr_connections` | gauge | активные подключения к хабу SignalR |
| `support_chat_operators_online` | gauge | уникальные операторы с активным подключением |
| `support_chat_closed_conversations_30d` | gauge | закрытые диалоги за 30 дней |
| `support_chat_knowledge_base_conversations_30d` | gauge | закрытые через базу знаний |
| `support_chat_rated_conversations_30d` | gauge | закрытые диалоги с оценкой |
| `support_chat_ratings_count_30d` | gauge | полученные оценки |
| `support_chat_deflection_rate_percent` | gauge | deflection rate, 0–100 |
| `support_chat_average_csat` | gauge | средняя CSAT, 1–5 |
| `support_chat_rating_share_percent` | gauge | доля оценённых диалогов, 0–100 |
| `support_chat_first_response_average_seconds` | gauge | среднее время первого ответа |
| `support_chat_first_response_p95_seconds` | gauge | 95-й перцентиль первого ответа |
| `support_chat_business_metrics_updated_timestamp_seconds` | gauge | время последнего обновления |

### Пул соединений Npgsql

Метрики пула берутся из встроенного `Meter("Npgsql")` через
`System.Diagnostics.Metrics.MeterListener` и экспортируются в Prometheus без
дополнительных пакетов. Значения обновляются перед каждой сборкой `/metrics`.

| Метрика | Тип | Метки | Смысл |
| --- | --- | --- | --- |
| `npgsql_pool_connections` | gauge | `state` (`used`, `idle`) | соединения пула по состояниям |
| `npgsql_pool_connections_max` | gauge | — | максимальный размер пула |
| `npgsql_pool_pending_requests` | gauge | — | запросы, ожидающие соединение |
| `npgsql_pool_connection_timeouts_total` | counter | — | таймауты получения соединения |

### Процесс .NET

`DotNetStats` добавляет стандартные метрики процесса: `process_start_time_seconds`,
`process_cpu_seconds_total`, `process_working_set_bytes`,
`process_private_memory_bytes`, `process_virtual_memory_bytes`,
`process_open_handles`, `process_num_threads`, `dotnet_total_memory_bytes` и
`dotnet_collection_count_total` (с меткой `generation`).

### Сервер СУБД

`postgres_exporter` экспортирует состояние PostgreSQL: соединения к
`max_connections`, запросы по состояниям и ожиданиям событий, rollback и
deadlock транзакций. В приложении пул ограничен `Maximum Pool Size=10`, а
сервер — `max_connections=20`, поэтому запас соединений виден на дашборде.

## Дашборд

Папка Grafana — `Support Chat`, единственный дашборд — «Обзор» (обновление
раз в 10 секунд, по умолчанию последний час; окно можно выбрать вручную).
Стресс-тест наблюдается на тех же панелях, отдельного дашборда нет.

* **Бизнес-показатели** в верхней части: созданные обращения, активные
  диалоги, очередь, операторы онлайн, подключения SignalR и закрытые за 30
  дней обращения;
* **Качество поддержки за 30 дней**: deflection rate, CSAT, доля оценок,
  среднее и p95 времени первого ответа, возраст бизнес-метрик;
* **Золотые сигналы API**: доступность, RPS, доля `5xx`, p95/p99, запросы в
  работе; графики RPS по маршрутам, ошибок 4xx/5xx по статусам, p50/p95/p99 и
  p95 по маршрутам;
* **Сервер СУБД**: соединения к `max_connections`, активные и ожидающие
  запросы, rollback и deadlock;
* **Пул соединений Npgsql**: занято к максимуму, ожидающие соединение,
  таймауты и график занятых/простаивающих/максимальных соединений;
* **Процесс .NET**: CPU и память процесса, потоки и сборки мусора по
  поколениям;
* **Ресурсы контейнеров**: CPU и память всех сервисов `support-chat-*` к
  лимитам и доля throttled периодов CFS.

Для стресс-теста откройте дашборд «Обзор» перед запуском
`scripts/load_simulation.py`: на нём одновременно видны RPS, перцентили,
ошибки, очередь, подключения SignalR, пул Npgsql, сервер СУБД, процесс и
загрузка контейнеров к лимитам.
