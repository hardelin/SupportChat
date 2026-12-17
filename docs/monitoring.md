# Мониторинг

Документ описывает мониторинг лабораторной 7: метрики бэкенда, Prometheus,
Grafana и дашборды для инцидентов и стресс-тестов.

## Состав и доступ

* `backend` отдаёт `GET /metrics` в текстовом формате Prometheus только внутри
  сети compose; nginx-gateway на `/metrics` возвращает `404`.
* `prometheus` (`prom/prometheus:v3.17.0`) собирает метрики `backend:8080` и
  `cadvisor:8080` каждые 15 секунд. Интерфейс — только на loopback:
  `http://127.0.0.1:9090`. Хранение — 15 дней или 256 МБ.
* `grafana` (`grafana/grafana:13.4.0`) доступна только на loopback:
  `http://localhost:3000`. Логин и пароль — `GRAFANA_ADMIN_USER` и
  `GRAFANA_ADMIN_PASSWORD` из `.env`; пароль генерирует
  `scripts/generate-secrets.*`. Регистрация и анонимный вход отключены.
* `cadvisor` (`ghcr.io/google/cadvisor:v0.61.1`) отдаёт ресурсы контейнеров
  внутри compose; порт на хост не публикуется. Prometheus оставляет только
  `container_cpu_usage_seconds_total` и `container_memory_working_set_bytes`
  контейнеров `backend`, `postgres`, `frontend` и `gateway`, а имена берёт из
  метки `name`. cAdvisor читает сокеты Docker и containerd (Docker Desktop
  использует containerd), поэтому имена и образы контейнеров доступны без
  лишних меток.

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

### Бизнес-метрики

Фоновый сервис раз в 30 секунд считает метрики продукта из раздела 3.2 PRD
через существующий `AnalyticsService` за скользящее окно 30 дней. Если оценок
или закрытых диалогов нет, необязательные значения отдаются как `NaN`, а не
как ложный ноль. При ошибке БД последние значения сохраняются, а возраст
данных виден по метке времени.

| Метрика | Тип | Смысл |
| --- | --- | --- |
| `support_chat_active_conversations` | gauge | диалоги в статусах `waiting` и `active` |
| `support_chat_queue_length` | gauge | диалоги в очереди (`waiting`) |
| `support_chat_closed_conversations_30d` | gauge | закрытые диалоги за 30 дней |
| `support_chat_knowledge_base_conversations_30d` | gauge | закрытые через базу знаний |
| `support_chat_rated_conversations_30d` | gauge | закрытые диалоги с оценкой |
| `support_chat_ratings_count_30d` | gauge | полученные оценки |
| `support_chat_deflection_rate_percent` | gauge | deflection rate, 0–100 |
| `support_chat_average_csat` | gauge | средняя CSAT, 1–5 |
| `support_chat_rating_share_percent` | gauge | доля оценённых диалогов, 0–100 |
| `support_chat_first_response_average_seconds` | gauge | среднее время первого ответа |
| `support_chat_first_response_p95_seconds` | gauge | 95-й перцентиль первого ответа |
| `support_chat_business_metrics_updated_timestamp_seconds` | gauge | время последнего успешного обновления |

### Процесс .NET

`DotNetStats` добавляет стандартные метрики процесса: `process_start_time_seconds`,
`process_cpu_seconds_total`, `process_working_set_bytes`,
`process_private_memory_bytes`, `process_virtual_memory_bytes`,
`process_open_handles`, `process_num_threads`, `dotnet_total_memory_bytes` и
`dotnet_collection_count_total`.

## Дашборды

Папка Grafana — `Support Chat`.

### «Обзор» — инциденты в проде

* верхний ряд: доступность API (`up`), RPS, доля `5xx`, p95 задержки,
  запросы в обработке и возраст бизнес-метрик;
* трафик: RPS по маршрутам, ошибки `4xx`/`5xx` по маршрутам и статусам,
  задержка p50/p95/p99;
* ресурсы: CPU и память контейнеров `backend`, `postgres`, `frontend`, `gateway`;
* бизнес: активные диалоги, очередь, закрытые за 30 дней, deflection rate,
  CSAT, доля оценок, среднее и p95 времени первого ответа, график очереди и
  активных диалогов.

### «Стресс-тест»

* текущие RPS, p95/p99, доля `5xx`, запросы в обработке и очередь;
* нагрузка по маршрутам, ошибки по статусам, p50/p95/p99 и p95 по маршрутам;
* CPU и память `backend` и `postgres`;
* очередь и активные диалоги во время прогона.

Запустите стресс-тест из README и откройте дашборд «Стресс-тест»: интервал
обновления 10 секунд, окно по умолчанию — последние 30 минут.
