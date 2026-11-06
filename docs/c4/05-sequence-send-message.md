# Последовательность: отправка сообщения посетителем

**Сценарий:** посетитель отправляет сообщение в существующий диалог.
**Метод:** `POST /v1/conversations/{conversation-id}/messages`.
**Связанные требования:** FR-03, FR-04, FR-12, FR-24, FR-28.

```mermaid
sequenceDiagram
    autonumber
    actor Visitor as Посетитель
    participant Widget as Виджет
    participant API as API сообщений
    participant Auth as Auth / RateLimit
    participant Service as MessageService
    participant Idem as IdempotencyService
    participant ConvRepo as ConversationRepository
    participant MsgRepo as MessageRepository
    participant DB as PostgreSQL

    Visitor->>Widget: Вводит текст и нажимает «Отправить»
    Widget->>API: POST /v1/conversations/{id}/messages
    Note right of Widget: Authorization: Bearer visitorToken<br/>Idempotency-Key: UUID<br/>Content-Type: application/json
    API->>Auth: Проверить токен, владельца и лимит
    alt Токен отсутствует или неверен
        Auth-->>API: 401
        API-->>Widget: Error 401
    else Лимит 20 сообщений в минуту превышен
        Auth-->>API: 429
        API-->>Widget: Error 429 + Retry-After
    else Токен не принадлежит этому диалогу
        Auth-->>API: 403
        API-->>Widget: Error 403
    else Доступ разрешён
        API->>Service: SendMessage(id, text, key)
        Service->>Idem: Find(key)
        Idem->>DB: SELECT idempotency_records
        alt Ключ уже обработан
            DB-->>Idem: response_body
            Idem-->>Service: сохранённый ответ
            Service-->>API: Message
            API-->>Widget: 201 (повтор, без новой записи)
        else Новый запрос
            Service->>ConvRepo: GetById(id)
            ConvRepo->>DB: SELECT conversation + visitor_access
            DB-->>ConvRepo: строка
            ConvRepo-->>Service: Conversation
            Service->>Service: Проверить статус waiting/active
            alt Статус closed
                Service-->>API: Conflict
                API-->>Widget: Error 409
            else Статус допустим
                Service->>MsgRepo: Add(message)
                MsgRepo->>DB: BEGIN
                MsgRepo->>DB: INSERT messages
                MsgRepo->>DB: UPDATE conversations SET updated_at
                MsgRepo->>DB: INSERT analytics_events (message_sent)
                MsgRepo->>DB: COMMIT
                DB-->>MsgRepo: Message
                MsgRepo-->>Service: Message
                Service-->>API: Message
                API-->>Widget: 201 Created + Location
                Widget->>Widget: Добавить сообщение в переписку
                Widget->>Widget: Запросить подсказки из базы знаний
            end
        end
    end
```

## Пояснения

* Для оператора в этой же операции добавляются проверки: диалог должен быть
  `active` и назначен этому оператору. Чужой активный диалог — `403`,
  `waiting` — `409`, `closed` — `409`.
* Текст обрезается по краям, после чего проверяется длина 1–4000 символов.
* Транзакция включает сообщение, обновление `conversations.updated_at` и
  событие `message_sent`; частично сохранённое сообщение невозможно.
* `Idempotency-Key` необязателен в контракте, но виджет отправляет его всегда.
* При повторном запросе с тем же ключом возвращается первый ответ; новый
  `message_no` не выделяется.
