# C4: компоненты API

**Уровень:** Component. **Цель:** показать слои и ответственность внутри
`Support Chat API`. Presentation принимает HTTP-запросы, Application выполняет
сценарии, Data инкапсулирует SQL. Зависимости направлены сверху вниз; домен не
знает о PostgreSQL.

## Диаграмма

```mermaid
flowchart TB
    subgraph api["Support Chat API"]
        direction TB
        subgraph pres["Presentation"]
            direction LR
            rest["REST endpoints<br/><em>Minimal API</em>"]
            auth["Auth, limits, errors<br/><em>Middleware</em>"]
        end
        subgraph app["Application"]
            direction LR
            chatSvc["ChatService<br/><em>диалоги, сообщения, оценки</em>"]
            kbSvc["KnowledgeBaseService<br/><em>поиск статей</em>"]
            sessionSvc["OperatorSessionService<br/><em>вход и сессии</em>"]
            platformSvc["Idempotency & Analytics<br/><em>повторы, события, метрики</em>"]
        end
        subgraph data["Data / Npgsql"]
            direction LR
            chatRepo["ChatRepository<br/><em>диалоги, сообщения, оценки</em>"]
            directoryRepo["DirectoryRepository<br/><em>операторы, сессии, статьи</em>"]
            platformRepo["PlatformRepository<br/><em>ключи, события</em>"]
        end
        jobs["Background jobs<br/><em>IHostedService</em>"]
    end

    db[("PostgreSQL 18<br/><em>support_chat</em>")]

    rest -->|"проверяет доступ"| auth
    rest -->|"сценарии"| chatSvc
    rest -->|"статьи"| kbSvc
    rest -->|"сессии"| sessionSvc
    sessionSvc -->|"JWT"| auth

    chatSvc -->|"чтение / запись"| chatRepo
    chatSvc -->|"повторы и события"| platformSvc
    kbSvc -->|"поиск"| directoryRepo
    sessionSvc -->|"операторы"| directoryRepo
    platformSvc -->|"чтение / запись"| platformRepo

    jobs -->|"автозакрытие"| chatSvc
    jobs -->|"очистка"| platformRepo

    chatRepo -->|"SQL"| db
    directoryRepo -->|"SQL"| db
    platformRepo -->|"SQL"| db

    classDef boundary fill:#1b2a3a,stroke:#3d5a78,color:#dbe7f3
    classDef component fill:#438dd5,stroke:#2e6295,color:#fff
    classDef database fill:#2b5b84,stroke:#1d3f5c,color:#fff
    class api,pres,app,data boundary
    class rest,auth,chatSvc,kbSvc,sessionSvc,platformSvc,chatRepo,directoryRepo,platformRepo,jobs component
    class db database
```

## Ответственность компонентов

На диаграмме компоненты сгруппированы, чтобы не перегружать визуальную схему:
`ChatService` объединяет сценарии диалогов, сообщений и оценок, а репозитории
сгруппированы по данным. Детальное деление перечислено ниже.

| Компонент | Ответственность | Основные методы API |
| --- | --- | --- |
| REST endpoints | Валидация path/query, вызовы сценариев, коды ответов | все методы `/v1` |
| Auth, limits and errors | Аутентификация, `401/403`, `429`, единый `Error` | защищённые методы; для публичной базы знаний — только `Error` |
| ChatService | Статусы, очередь, назначение, сообщения, системные сообщения, CSAT | `POST/GET/PATCH` диалогов, `GET/POST` сообщений, `PUT` оценки |
| KnowledgeBaseService | Поиск опубликованных статей по `search_vector` | `GET /v1/knowledge-base/articles[/{id}]` |
| OperatorSessionService | Проверка пароля, JWT RS256, отзыв сессии | `POST/DELETE /v1/operator-sessions` |
| Idempotency & Analytics | Хеш запроса, ответ первого запроса, TTL 24 часа, события и метрики из PRD 3.2 для внутреннего отчёта | создание диалога и отправка сообщения |
| ChatRepository | SQL по диалогам, сообщениям и оценкам, `after`-пагинация | — |
| DirectoryRepository | SQL по операторам, сессиям и статьям базы знаний | — |
| PlatformRepository | SQL по ключам идемпотентности и событиям аналитики | — |
| Background jobs | Автозакрытие через 7 дней, очистка данных, истёкшие сессии | — |

### Детальное деление внутри групп

| Группа | Входит |
| --- | --- |
| ChatService | `ConversationService`, `MessageService`, `RatingService` |
| ChatRepository | `ConversationRepository`, `MessageRepository`, `RatingRepository` |
| DirectoryRepository | `OperatorRepository`, `ArticleRepository` |
| PlatformRepository | `IdempotencyRepository` |
| Analytics | `AnalyticsService`, `AnalyticsRepository` |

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
