# Последовательность: оценка CSAT (Ф-2)

**Сценарий:** посетитель ставит или меняет оценку после закрытия диалога.
**Метод:** `PUT /v1/conversations/{conversation-id}/rating`.
**Связанные требования:** FR-20, FR-21, FR-22.

```mermaid
sequenceDiagram
    autonumber
    actor Visitor as Посетитель
    participant Widget as Виджет
    participant API as API оценки
    participant Auth as Auth
    participant Service as RatingService
    participant ConvRepo as ConversationRepository
    participant RatingRepo as RatingRepository
    participant DB as PostgreSQL

    Visitor->>Widget: Выбирает 1–5 и оставляет комментарий
    Widget->>API: PUT /v1/conversations/{id}/rating
    Note right of Widget: Authorization: Bearer visitorToken<br/>score: 1..5, comment <= 500
    API->>Auth: Проверить visitorToken и владельца
    alt Нет доступа или чужой диалог
        Auth-->>API: 401/403
        API-->>Widget: Error
    else Доступ разрешён
        API->>Service: PutRating(id, score, comment)
        Service->>ConvRepo: GetById(id)
        ConvRepo->>DB: SELECT status
        DB-->>ConvRepo: status
        ConvRepo-->>Service: Conversation
        alt Статус не closed
            Service-->>API: Conflict
            API-->>Widget: Error 409
        else Статус closed
            Service->>RatingRepo: Upsert(rating)
            RatingRepo->>DB: INSERT ...<br/>ON CONFLICT (conversation_id) DO UPDATE
            DB-->>RatingRepo: Rating
            RatingRepo-->>Service: Rating
            Service-->>API: Rating
            API-->>Widget: 200 Rating
            Widget->>Visitor: Показать подтверждение
        end
    end
```

## Пояснения

* Оценка доступна только владельцу диалога; оператор получает `403`.
* Одна оценка на диалог; повторный `PUT` перезаписывает `score` и `comment`.
* `createdAt` в ответе — время последнего сохранения оценки.
* Оценка не меняет статус диалога и не влияет на распределение очереди.
