# Логическая схема базы данных

Схема построена по правилам реляционной модели: отношения, атрибуты, один
первичный ключ (`PK`), альтернативные ключи (`UK`) и внешние ключи (`FK`).
Целевая СУБД — PostgreSQL 18; физическая реализация —
[`physical-schema.sql`](physical-schema.sql).

## Диаграмма

```mermaid
erDiagram
    operators {
        uuid id PK
        text email UK
        text password_hash
        text display_name
        boolean is_active
        timestamptz created_at
    }

    operator_sessions {
        uuid session_id PK
        uuid operator_id FK
        timestamptz issued_at
        timestamptz expires_at
        timestamptz revoked_at
    }

    conversations {
        uuid id PK
        conversation_status status
        resolution_type resolution
        uuid assigned_operator_id FK
        text source_url
        timestamptz created_at
        timestamptz updated_at
        timestamptz closed_at
    }

    visitor_accesses {
        uuid conversation_id PK
        bytea token_hash UK
        timestamptz created_at
    }

    messages {
        uuid id PK
        uuid conversation_id FK
        message_author_type author_type
        text author_name
        uuid author_operator_id FK
        text body
        bigint message_no UK
        timestamptz created_at
    }

    ratings {
        uuid conversation_id PK
        smallint score
        text comment
        timestamptz created_at
    }

    knowledge_articles {
        uuid id PK
        text slug UK
        text title
        text summary
        text url
        text body_markdown
        boolean is_published
        tsvector search_vector
        timestamptz updated_at
    }

    analytics_events {
        bigint id PK
        uuid conversation_id FK
        analytics_event_type event_type
        uuid operator_id FK
        uuid message_id FK
        smallint score
        timestamptz created_at
    }

    idempotency_records {
        bytea key_hash PK
        uuid actor_id
        bytea request_hash
        smallint response_status
        jsonb response_body
        timestamptz created_at
        timestamptz expires_at
    }

    operators ||--o{ operator_sessions : "имеет"
    operators |o--o{ conversations : "назначен"
    operators |o--o{ messages : "автор"
    operators |o--o{ analytics_events : "действует"
    conversations ||--o{ messages : "содержит"
    conversations ||--o| visitor_accesses : "защищён"
    conversations ||--o| ratings : "оценён"
    conversations ||--o{ analytics_events : "порождает"
    messages |o--o{ analytics_events : "событие"
```

## Отношения

| Отношение | Смысл | Ключи и кардинальность |
| --- | --- | --- |
| `operators` | Учётные записи операторов | `id` PK; `email` UK |
| `operator_sessions` | Сессии для отзыва JWT | `session_id` PK; `operator_id` FK → `operators.id`; N:1 |
| `conversations` | Диалоги | `id` PK; `assigned_operator_id` FK → `operators.id`; N:1, необязательный |
| `visitor_accesses` | Хеш токена посетителя | `conversation_id` PK, FK → `conversations.id`; `token_hash` UK; 1:0..1 |
| `messages` | Сообщения диалога | `id` PK; `conversation_id` FK; `author_operator_id` FK, NULL для `visitor`/`system`; `message_no` UK; N:1 |
| `ratings` | CSAT, одна на диалог | `conversation_id` PK, FK → `conversations.id`; 1:0..1 |
| `knowledge_articles` | Опубликованные статьи | `id` PK; `slug` UK |
| `analytics_events` | События из раздела 13 PRD | `id` PK; `conversation_id` FK NOT NULL; `operator_id`, `message_id` — FK NULL; N:1 |
| `idempotency_records` | Ответы для повторных запросов | `key_hash` PK; `actor_id` без FK, см. ниже |

## Описание отношений

### `operators`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `id` | `uuid` | PK, default `gen_random_uuid()` | Идентификатор оператора |
| `email` | `text` | UK, `email = lower(email)`, 3–254 символа | Рабочая почта; регистрируется через `POST /v1/operators` |
| `password_hash` | `text` | NOT NULL | Argon2id-хеш, не возвращается API |
| `display_name` | `text` | NOT NULL, 1–100 символов | Отображаемое имя |
| `is_active` | `boolean` | NOT NULL, default `true` | Мягкое отключение вместо удаления |
| `created_at` | `timestamptz` | NOT NULL, default `now()` | Когда создана учётная запись |

### `operator_sessions`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `session_id` | `uuid` | PK, default `gen_random_uuid()` | `sessionId` в API; попадает в JWT |
| `operator_id` | `uuid` | FK → `operators.id`, NOT NULL | Владелец сессии |
| `issued_at` | `timestamptz` | NOT NULL, default `now()` | Время входа |
| `expires_at` | `timestamptz` | NOT NULL, `> issued_at` | Через 12 часов |
| `revoked_at` | `timestamptz` | NULL | Заполняется при выходе; старый JWT недействителен |

### `conversations`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `id` | `uuid` | PK, default `gen_random_uuid()` | `conversationId` в API |
| `status` | `conversation_status` | NOT NULL, default `waiting` | `waiting`, `active`, `closed` |
| `resolution` | `resolution_type` | NULL | Только для `closed`; `operator`, `knowledge-base`, `unresolved` |
| `assigned_operator_id` | `uuid` | FK → `operators.id`, NULL | Назначенный оператор |
| `source_url` | `text` | NULL, до 2048 символов | Страница, с которой открыт виджет |
| `created_at` | `timestamptz` | NOT NULL, default `now()` | Создание диалога |
| `updated_at` | `timestamptz` | NOT NULL, default `now()` | Последнее сообщение или смена статуса |
| `closed_at` | `timestamptz` | NULL | Только для `closed`, не меняется при повторном закрытии |

Ограничения согласованности:

* `status = 'closed'` ⇔ `resolution IS NOT NULL` и `closed_at IS NOT NULL`;
* `status = 'active'` требует `assigned_operator_id IS NOT NULL`;
* `status = 'waiting'` требует `assigned_operator_id IS NULL`;
* `updated_at >= created_at`, `closed_at >= created_at`.

### `visitor_accesses`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `conversation_id` | `uuid` | PK, FK → `conversations.id` | Один токен на диалог |
| `token_hash` | `bytea` | UK, NOT NULL, 32 байта | SHA-256 от `visitorToken`, сам токен не хранится |
| `created_at` | `timestamptz` | NOT NULL, default `now()` | Когда выдан токен |

### `messages`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `id` | `uuid` | PK, default `gen_random_uuid()` | `messageId` в API |
| `conversation_id` | `uuid` | FK → `conversations.id`, NOT NULL | Диалог |
| `author_type` | `message_author_type` | NOT NULL | `visitor`, `operator`, `system` |
| `author_name` | `text` | NOT NULL, 1–100 символов | Снимок имени на момент сообщения |
| `author_operator_id` | `uuid` | FK → `operators.id`, NULL | Заполнен только для `operator` |
| `body` | `text` | NOT NULL, 1–4000 символов после trim | Текст без HTML |
| `message_no` | `bigint` | UK, identity | Внутренний порядок; в API не отдаётся |
| `created_at` | `timestamptz` | NOT NULL, default `now()` | Время приёма |

Ограничение: `author_type = 'operator'` ⇔ `author_operator_id IS NOT NULL`.

### `ratings`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `conversation_id` | `uuid` | PK, FK → `conversations.id` | Одна оценка на диалог |
| `score` | `smallint` | NOT NULL, 1–5 | CSAT |
| `comment` | `text` | NULL, 1–500 символов после trim | Необязательный комментарий |
| `created_at` | `timestamptz` | NOT NULL, default `now()` | Время последнего сохранения; API `Rating.createdAt` |

### `knowledge_articles`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `id` | `uuid` | PK, default `gen_random_uuid()` | `articleId` в API |
| `slug` | `text` | UK, шаблон `^[a-z0-9]+(-[a-z0-9]+)*$` | Человекочитаемый идентификатор |
| `title` | `text` | NOT NULL, 1–200 символов | Заголовок |
| `summary` | `text` | NOT NULL, 1–300 символов | Краткое описание |
| `url` | `text` | NOT NULL, `http(s)://`, до 2048 символов | Публичная ссылка |
| `body_markdown` | `text` | NOT NULL, 1–20000 символов | Полный текст статьи |
| `is_published` | `boolean` | NOT NULL, default `true` | Снятые статьи не попадают в поиск |
| `search_vector` | `tsvector` | Генерируемое | `to_tsvector('russian', title + summary + body)` |
| `updated_at` | `timestamptz` | NOT NULL, default `now()` | Когда статья обновлялась |

### `analytics_events`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `id` | `bigint` | PK, identity | Суррогатный ключ события |
| `conversation_id` | `uuid` | FK → `conversations.id`, NOT NULL | Все события привязаны к диалогу |
| `event_type` | `analytics_event_type` | NOT NULL | Пять событий из раздела 13 PRD |
| `operator_id` | `uuid` | FK → `operators.id`, NULL | Для `conversation_taken` |
| `message_id` | `uuid` | FK → `messages.id`, NULL | Для `message_sent` |
| `score` | `smallint` | NULL, 1–5 | Для `rating_submitted` |
| `created_at` | `timestamptz` | NOT NULL, default `now()` | Время события |

`authorType` для `message_sent` и `resolution` для `conversation_closed` из
таблицы событий PRD не дублируются: они восстанавливаются по `message_id` и
`conversation_id`. Автор сообщения неизменяем, а итог закрытого диалога не
меняется при повторном закрытии, поэтому соединение даёт те же значения.

### `idempotency_records`

| Атрибут | Тип | Ограничения | Комментарий |
| --- | --- | --- | --- |
| `key_hash` | `bytea` | PK, 32 байта | SHA-256-хеш значения `Idempotency-Key` в области актора |
| `actor_id` | `uuid` | NULL | `operatorId` или `conversationId`; без FK, актор может быть посетителем |
| `request_hash` | `bytea` | NOT NULL, 32 байта | Хеш метода, пути и тела |
| `response_status` | `smallint` | NOT NULL, 200–599 | Код первого ответа |
| `response_body` | `jsonb` | NOT NULL | Тело первого ответа |
| `created_at` | `timestamptz` | NOT NULL, default `now()` | Когда обработан первый запрос |
| `expires_at` | `timestamptz` | NOT NULL, `> created_at` | Через 24 часа |

Ключ уникален в области актора: хеш считается от значения `Idempotency-Key`
и области (оператор или диалог посетителя; для анонимного создания диалога —
IP-адрес). Поэтому одинаковый UUID у разных клиентов не возвращает чужой ответ.
Сам ключ в открытом виде не хранится. `actor_id` хранит идентификатор созданного
ресурса (диалога) и используется при построении `Location`.

## Нормализация и осознанные решения

* Схема находится в 3НФ: диалог, сообщение и оценка не дублируют друг друга.
* `messages.author_name` — осознанный снимок: имя оператора может измениться,
  но историческая переписка должна остаться прежней.
* `messages.author_operator_id` хранится отдельно от снимка имени, чтобы можно
  было связать сообщение с учётной записью.
* `lastMessage` не хранится: он собирается запросом к `messages` с фильтром
  `author_type IN ('visitor', 'operator')`, как требует PRD 9.3.
* `queue` не хранится: позиция — количество `waiting`-диалогов с более ранним
  `created_at` плюс 1; оценка ожидания считается по истории.
* `knowledge_articles.search_vector` — производный атрибут для полнотекстового
  поиска; исходные текстовые поля остаются источником истины.
* `analytics_events` — журнал событий; метрики считаются запросами, а не
  хранятся в отдельных агрегатах. Те же запросы использует внутренний отчёт
  FR-27; публичного API для метрик нет.

## Индексы

| Индекс | Назначение |
| --- | --- |
| `conversations(created_at) WHERE status = 'waiting'` | Очередь FIFO |
| `conversations(assigned_operator_id, updated_at DESC)` | Активные диалоги оператора |
| `messages(conversation_id, message_no)` | Выдача сообщений и `after`-пагинация |
| `operator_sessions(operator_id, expires_at DESC)` | Проверка и отзыв сессий |
| `knowledge_articles USING gin(search_vector)` | Полнотекстовый поиск |
| `analytics_events(conversation_id, created_at)` | События диалога |
| `idempotency_records(expires_at)` | Очистка просроченных ключей |

## Соответствие API

| Объект API | Источник |
| --- | --- |
| `Conversation` | `conversations` + `operators` + последнее сообщение + `ratings` |
| `Message` | `messages` |
| `Rating` | `ratings` |
| `OperatorRef` | `operators.id`, `operators.display_name` |
| `QueueInfo` | Вычисляется из `conversations` и истории первых ответов |
| `KnowledgeArticle` | `knowledge_articles` |
| `OperatorSession` | `operator_sessions` + `operators` |
| `Error` | Не хранится; формируется API |

Ограничения длины и перечисления совпадают с `API.yaml`: текст 1–4000,
комментарий до 500, `lastMessage` до 120, оценки 1–5, статусы и итоги — те же
значения. Правила удаления: диалоги и связанные данные — через 90 дней после
`closed_at`; сессии — через 24 часа после `expires_at`.
