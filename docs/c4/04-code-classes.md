# C4: классы домена (Code, опционально)

**Уровень:** Code. Диаграмма показывает доменные объекты и перечисления.
Интерфейсы репозиториев вынесены в таблицу ниже, чтобы не перегружать схему
связями. DTO API (`ConversationResponse`, `MessageResponse`, `RatingResponse`)
не дублируются: они собираются в Presentation из домена.

```mermaid
classDiagram
    class Conversation {
        +Guid Id
        +ConversationStatus Status
        +Resolution? Resolution
        +Guid? AssignedOperatorId
        +string? SourceUrl
        +DateTimeOffset CreatedAt
        +DateTimeOffset UpdatedAt
        +DateTimeOffset? ClosedAt
    }

    class Message {
        +Guid Id
        +Guid ConversationId
        +MessageAuthorType AuthorType
        +string AuthorName
        +Guid? AuthorOperatorId
        +string Text
        +long MessageNo
        +DateTimeOffset CreatedAt
    }

    class Rating {
        +Guid ConversationId
        +short Score
        +string? Comment
        +DateTimeOffset CreatedAt
    }

    class Operator {
        +Guid Id
        +string Email
        +string PasswordHash
        +string DisplayName
        +bool IsActive
        +DateTimeOffset CreatedAt
    }

    class OperatorSession {
        +Guid SessionId
        +Guid OperatorId
        +DateTimeOffset IssuedAt
        +DateTimeOffset ExpiresAt
        +DateTimeOffset? RevokedAt
    }

    class VisitorAccess {
        +Guid ConversationId
        +byte[] TokenHash
        +DateTimeOffset CreatedAt
    }

    class KnowledgeArticle {
        +Guid Id
        +string Slug
        +string Title
        +string Summary
        +string Url
        +string BodyMarkdown
        +bool IsPublished
        +DateTimeOffset UpdatedAt
    }

    class IdempotencyRecord {
        +byte[] KeyHash
        +Guid? ActorId
        +byte[] RequestHash
        +int ResponseStatus
        +string ResponseBody
        +DateTimeOffset CreatedAt
        +DateTimeOffset ExpiresAt
    }

    class AnalyticsEvent {
        +long Id
        +Guid ConversationId
        +AnalyticsEventType EventType
        +Guid? OperatorId
        +Guid? MessageId
        +short? Score
        +DateTimeOffset CreatedAt
    }

    class ConversationStatus {
        <<enumeration>>
        waiting
        active
        closed
    }

    class Resolution {
        <<enumeration>>
        operator
        knowledge-base
        unresolved
    }

    class MessageAuthorType {
        <<enumeration>>
        visitor
        operator
        system
    }

    class AnalyticsEventType {
        <<enumeration>>
        conversation_created
        conversation_taken
        message_sent
        conversation_closed
        rating_submitted
    }

    Conversation "1" --> "*" Message : содержит
    Conversation "1" --> "0..1" VisitorAccess : защищён
    Conversation "1" --> "0..1" Rating : оценён
    Operator "0..1" --> "*" Conversation : назначен
    Operator "0..1" --> "*" Message : автор
    Operator "1" --> "*" OperatorSession : имеет
    Operator "0..1" --> "*" AnalyticsEvent : действует
    Conversation "1" --> "*" AnalyticsEvent : порождает
    Message "0..1" --> "*" AnalyticsEvent : событие
    Conversation --> ConversationStatus
    Conversation --> Resolution
    Message --> MessageAuthorType
    AnalyticsEvent --> AnalyticsEventType
```

## Интерфейсы репозиториев

| Интерфейс | Основные методы | Назначение |
| --- | --- | --- |
| `ConversationRepository` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateStatusAsync`, `CountQueueAsync`, `GetFirstResponseAsync` | Диалоги, очередь и первая ответная реакция |
| `MessageRepository` | `ListAfterAsync`, `AddAsync` | Сообщения и `after`-пагинация |
| `RatingRepository` | `UpsertAsync` | Одна оценка CSAT на диалог |
| `OperatorRepository` | `FindByEmailAsync`, `CreateSessionAsync`, `RevokeSessionAsync` | Операторы и сессии |
| `ArticleRepository` | `SearchPublishedAsync`, `GetPublishedByIdAsync` | Опубликованные статьи базы знаний |
| `IdempotencyRepository` | `FindAsync`, `SaveAsync`, `DeleteExpiredAsync` | Ключи идемпотентности |
| `AnalyticsRepository` | `AppendAsync`, `GetMetricsAsync` | События и метрики |

## Пояснения

* `MessageNo` — внутренний монотонный номер для стабильного порядка и
  `after`-пагинации; в API не возвращается.
* `Rating.CreatedAt` — время последнего сохранения оценки (повторный `PUT`
  обновляет его), что соответствует описанию `Rating.createdAt` в API.
* `IdempotencyRecord.KeyHash` — SHA-256 значения `Idempotency-Key` вместе
  с областью актора; сам ключ в открытом виде не хранится и в модель не попадает.
* `IdempotencyRecord.ActorId` может быть `null` для создания диалога, когда
  посетитель ещё не имеет `conversationId`; ключ при этом уникален в области
  IP-адреса.
* `ConversationStatus`, `Resolution`, `MessageAuthorType` и `AnalyticsEventType`
  совпадают с перечислениями API и типами PostgreSQL.
* Репозитории возвращают доменные объекты; SQL и `NpgsqlDataReader` не выходят
  за пределы слоя Data.
