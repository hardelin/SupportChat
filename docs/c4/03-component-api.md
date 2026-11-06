# C4: компоненты API

**Уровень:** Component. **Цель:** показать слои и ответственность внутри
`Support Chat API`. Presentation принимает HTTP-запросы, Application выполняет
сценарии, Data инкапсулирует SQL. Зависимости направлены сверху вниз; домен не
знает о PostgreSQL.

## Диаграмма

```mermaid
C4Component
    title Support Chat API — компоненты

    Container_Boundary(api, "Support Chat API") {
        Component(restConversations, "Conversation endpoints", "Minimal API", "POST /v1/conversations, GET /v1/conversations, GET/PATCH /v1/conversations/{id}")
        Component(restMessages, "Message endpoints", "Minimal API", "GET/POST /v1/conversations/{id}/messages")
        Component(restRatings, "Rating endpoint", "Minimal API", "PUT /v1/conversations/{id}/rating")
        Component(restKb, "Knowledge base endpoints", "Minimal API", "GET /v1/knowledge-base/articles[/{id}]")
        Component(restSessions, "Operator session endpoints", "Minimal API", "POST /v1/operator-sessions, DELETE /v1/operator-sessions/{id}")

        Component(auth, "Auth, limits and errors", "Middleware", "JWT и visitorToken, rate limiting, единый Error, CORS")

        Component(conversationSvc, "ConversationService", "Application", "Создание, выборка, очередь, взятие и закрытие диалога")
        Component(messageSvc, "MessageService", "Application", "Валидация, доступ, порядок сообщений, системные сообщения")
        Component(ratingSvc, "RatingService", "Application", "CSAT только для закрытого диалога")
        Component(kbSvc, "KnowledgeBaseService", "Application", "Поиск опубликованных статей и выдача подсказок")
        Component(sessionSvc, "OperatorSessionService", "Application", "Вход, выпуск JWT, завершение сессии")
        Component(idempotencySvc, "IdempotencyService", "Application", "Повтор запроса в течение 24 часов")
        Component(analyticsSvc, "AnalyticsService", "Application", "События и расчёт метрик")

        Component(conversationRepo, "ConversationRepository", "Data / Npgsql", "SQL по conversations, очередью и первой ответной реакцией")
        Component(messageRepo, "MessageRepository", "Data / Npgsql", "SQL по messages и after-пагинации")
        Component(directoryRepo, "DirectoryRepository", "Data / Npgsql", "operators, operator_sessions, knowledge_articles")
        Component(idempotencyRepo, "IdempotencyRepository", "Data / Npgsql", "idempotency_records")
        Component(analyticsRepo, "AnalyticsRepository", "Data / Npgsql", "analytics_events и агрегаты")

        Component(jobs, "Background jobs", "IHostedService", "Автозакрытие через 7 дней, очистка данных, истёкшие сессии")
    }

    ContainerDb(db, "PostgreSQL 18", "PostgreSQL", "Таблицы из docs/data/physical-schema.sql")

    Rel(restConversations, auth, "Проверяет доступ")
    Rel(restMessages, auth, "Проверяет доступ")
    Rel(restRatings, auth, "Проверяет доступ")
    Rel(restSessions, auth, "Проверяет доступ")

    Rel(restConversations, conversationSvc, "Вызывает")
    Rel(restMessages, messageSvc, "Вызывает")
    Rel(restRatings, ratingSvc, "Вызывает")
    Rel(restKb, kbSvc, "Вызывает")
    Rel(restSessions, sessionSvc, "Вызывает")

    Rel(conversationSvc, conversationRepo, "Читает и пишет")
    Rel(conversationSvc, idempotencySvc, "Проверяет повтор")
    Rel(conversationSvc, analyticsSvc, "Публикует события")
    Rel(messageSvc, messageRepo, "Читает и пишет")
    Rel(messageSvc, idempotencySvc, "Проверяет повтор")
    Rel(messageSvc, analyticsSvc, "Публикует события")
    Rel(ratingSvc, conversationRepo, "Проверяет статус")
    Rel(ratingSvc, analyticsSvc, "Публикует события")
    Rel(kbSvc, directoryRepo, "Ищет статьи")
    Rel(sessionSvc, directoryRepo, "Проверяет оператора")
    Rel(sessionSvc, auth, "Выпускает JWT")
    Rel(idempotencySvc, idempotencyRepo, "Читает и пишет")
    Rel(analyticsSvc, analyticsRepo, "Пишет события")
    Rel(jobs, conversationSvc, "Закрывает неактивные")
    Rel(jobs, analyticsRepo, "Пишет служебные события")

    Rel(conversationRepo, db, "SQL")
    Rel(messageRepo, db, "SQL")
    Rel(directoryRepo, db, "SQL")
    Rel(idempotencyRepo, db, "SQL")
    Rel(analyticsRepo, db, "SQL")
```

## Ответственность компонентов

| Компонент | Ответственность | Основные методы API |
| --- | --- | --- |
| Conversation endpoints | Валидация path/query, вызовы сценариев, коды ответов | `POST/GET /v1/conversations`, `GET/PATCH /v1/conversations/{id}` |
| Message endpoints | Приём и выдача сообщений, `after`, `limit` | `GET/POST /v1/conversations/{id}/messages` |
| Rating endpoint | Приём CSAT только от владельца | `PUT /v1/conversations/{id}/rating` |
| Knowledge base endpoints | Поиск и выдача статьи | `GET /v1/knowledge-base/articles[/{id}]` |
| Operator session endpoints | Вход и выход оператора | `POST/DELETE /v1/operator-sessions` |
| Auth, limits and errors | Единая аутентификация, `401/403`, `429`, формат `Error` | защищённые методы; для публичной базы знаний — только `Error` |
| ConversationService | Статусы, очередь, назначение, закрытие, системные сообщения | `POST/GET/PATCH` диалогов |
| MessageService | Проверка роли и статуса, порядок, идемпотентность отправки | `GET/POST` сообщений |
| RatingService | Один CSAT на диалог, `409` до закрытия | `PUT` оценки |
| KnowledgeBaseService | Поиск по `search_vector`, скрытие пустых подсказок | `GET` статей |
| OperatorSessionService | Проверка пароля, JWT RS256, отзыв сессии | `POST/DELETE` сессий |
| IdempotencyService | Хеш запроса, ответ первого запроса, TTL 24 часа | создание диалога и сообщения |
| AnalyticsService | События из раздела 13 PRD, агрегаты для отчёта | нет публичного метода |
| Repositories | SQL, транзакции, маппинг строк в домен | — |
| Background jobs | Периодические правила, не зависящие от запроса | — |

## Правила слоёв

* Presentation не содержит SQL и не принимает решений о статусах диалога.
* Application управляет транзакцией: сообщение и обновление `conversations`
  фиксируются вместе; событие аналитики пишется в той же транзакции.
* Data не знает об HTTP; репозитории возвращают доменные объекты или проекции.
* `visitorToken` и JWT проверяются до вызова Application; проверка владельца
  диалога выполняется в сервисе, потому что требует чтения `visitor_accesses`.
* Фоновые задачи вызывают те же сервисы, что и HTTP-сценарии, чтобы не
  дублировать правила закрытия и аналитики.

## Связь с другими уровнями

* Контейнеры — [`02-container.md`](02-container.md).
* Классы и интерфейсы — [`04-code-classes.md`](04-code-classes.md).
* Таблицы — [`../data/logical-schema.md`](../data/logical-schema.md).
