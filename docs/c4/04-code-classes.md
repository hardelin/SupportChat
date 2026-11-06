# C4: классы домена (Code, опционально)

**Уровень:** Code. Диаграмма показывает доменные объекты, перечисления и
интерфейсы репозиториев. DTO API (`ConversationResponse`, `MessageResponse`,
`RatingResponse`) не дублируются: они собираются в Presentation из домена.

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
        +Guid Key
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
        +Guid? ArticleId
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
        article_opened
        conversation_closed
        rating_submitted
    }

    class ConversationRepository {
        <<interface>>
        +GetByIdAsync(Guid id)
        +ListAsync(status, assignedTo, cursor, limit)
        +CreateAsync(Conversation conversation)
        +UpdateStatusAsync(Guid id, ConversationStatus status, Resolution? resolution)
        +CountQueueAsync()
        +GetFirstResponseAsync(Guid id)
    }

    class MessageRepository {
        <<interface>>
        +ListAfterAsync(Guid conversationId, Guid? afterId, int limit)
        +AddAsync(Message message)
    }

    class RatingRepository {
        <<interface>>
        +UpsertAsync(Rating rating)
    }

    class OperatorRepository {
        <<interface>>
        +FindByEmailAsync(string email)
        +CreateSessionAsync(OperatorSession session)
        +RevokeSessionAsync(Guid sessionId)
    }

    class ArticleRepository {
        <<interface>>
        +SearchPublishedAsync(string query, int limit)
        +GetPublishedByIdAsync(Guid id)
    }

    class IdempotencyRepository {
        <<interface>>
        +FindAsync(Guid key)
        +SaveAsync(IdempotencyRecord record)
        +DeleteExpiredAsync(DateTimeOffset now)
    }

    class AnalyticsRepository {
        <<interface>>
        +AppendAsync(AnalyticsEvent @event)
        +GetMetricsAsync(DateTimeOffset from, DateTimeOffset to)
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
    KnowledgeArticle "0..1" --> "*" AnalyticsEvent : открыта
    Conversation --> ConversationStatus
    Conversation --> Resolution
    Message --> MessageAuthorType
    AnalyticsEvent --> AnalyticsEventType
    ConversationRepository ..> Conversation
    MessageRepository ..> Message
    RatingRepository ..> Rating
    OperatorRepository ..> Operator
    ArticleRepository ..> KnowledgeArticle
    IdempotencyRepository ..> IdempotencyRecord
    AnalyticsRepository ..> AnalyticsEvent
```

## Пояснения

* `MessageNo` — внутренний монотонный номер для стабильного порядка и
  `after`-пагинации; в API не возвращается.
* `Rating.CreatedAt` — время последнего сохранения оценки (повторный `PUT`
  обновляет его), что соответствует описанию `Rating.createdAt` в API.
* `IdempotencyRecord.ActorId` может быть `null` для создания диалога, когда
  посетитель ещё не имеет `conversationId`; ключ при этом глобально уникален.
* `ConversationStatus`, `Resolution`, `MessageAuthorType` и `AnalyticsEventType`
  совпадают с перечислениями API и типами PostgreSQL.
* Репозитории возвращают доменные объекты; SQL и `NpgsqlDataReader` не выходят
  за пределы слоя Data.
