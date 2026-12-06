# Последовательность: получение сообщений оператором

> **Актуальность:** с лабораторной 5 периодический опрос заменён SignalR-хабом
> `/hubs/chat` (см. [ADR 0005](../adr/0005-realtime-and-keyset-pagination.md)).
> Диаграмма ниже описывает исходное решение лабораторной 2.

**Сценарий:** консоль оператора опрашивает сообщения открытого диалога.
**Метод:** `GET /v1/conversations/{conversation-id}/messages?after=<id>&limit=50`.
**Связанные требования:** FR-04, FR-10, FR-12, FR-15.

```mermaid
sequenceDiagram
    autonumber
    actor Operator as Оператор
    participant Console as Консоль
    participant API as API сообщений
    participant Auth as Auth
    participant Service as MessageService
    participant Repo as MessageRepository
    participant DB as PostgreSQL

    Operator->>Console: Открывает диалог
    loop Каждые 3 секунды, пока диалог открыт
        Console->>API: GET /v1/conversations/{id}/messages?after={lastId}&limit=50
        Note right of Console: Authorization: Bearer JWT
        API->>Auth: Проверить JWT и доступ к диалогу
        alt Нет доступа или токен истёк
            Auth-->>API: 401/403
            API-->>Console: Error
        else Доступ разрешён
            API->>Service: ListMessages(id, after, limit)
            Service->>Repo: ListAfter(id, after, limit)
            Repo->>DB: SELECT message_no для after
            DB-->>Repo: message_no
            Repo->>DB: SELECT * FROM messages<br/>WHERE conversation_id = :id<br/>AND message_no > :after<br/>ORDER BY message_no LIMIT :limit
            DB-->>Repo: строки
            Repo-->>Service: Message[]
            alt Есть новые сообщения
                Service-->>API: MessageList
                API-->>Console: 200 items
                Console->>Console: Отрисовать и запомнить последний id
            else Новых сообщений нет
                API-->>Console: 200 items=[]
            end
        end
    end
    Operator->>Console: Закрывает диалог
    Console->>API: PATCH /v1/conversations/{id} (status: closed, resolution: operator)
    API-->>Console: 200 Conversation
    Console->>Console: Остановить polling
```

## Пояснения

* Тот же метод использует виджет посетителя, но с `visitorToken`; посетитель
  видит только свой диалог.
* `after` — идентификатор последнего известного сообщения. Сервер переводит его
  в `message_no` и возвращает следующие сообщения в порядке приёма.
* Если `after` не передан, возвращаются последние `limit` сообщений — окно
  истории при первом открытии; `limit` — 1–100, по умолчанию 50.
* Системные сообщения (`authorType: system`) возвращаются наравне с остальными;
  в `lastMessage` они не попадают (PRD 9.3).
* `nextCursor` для сообщений не используется: клиент повторяет запрос с
  последним полученным `id`, пока не получит пустой список.
* Если диалог закрыт, консоль и виджет прекращают polling после получения
  статуса `closed`.
