-- Физическая схема Support Chat для PostgreSQL 18.
-- Соответствует логической схеме docs/data/logical-schema.md,
-- контракту API.yaml и PRD.md.
--
-- Применение:
--   psql -d support_chat -f docs/data/physical-schema.sql
--
-- Скрипт рассчитан на пустую базу. Повторный запуск требует предварительного
-- удаления схемы support_chat: DROP SCHEMA support_chat CASCADE;
--
-- Схема создаётся в отдельном namespace support_chat, чтобы не смешивать
-- таблицы приложения с системными и служебными объектами.

BEGIN;

CREATE SCHEMA IF NOT EXISTS support_chat;

-- Все объекты ниже создаются в support_chat; public остаётся только для
-- встроенных функций PostgreSQL.
SET search_path TO support_chat, public;

-- gen_random_uuid() входит в ядро PostgreSQL начиная с версии 13,
-- поэтому расширение pgcrypto не требуется.

-- ---------------------------------------------------------------------------
-- Перечисления
-- ---------------------------------------------------------------------------

-- Статус диалога. Совпадает с Conversation.status в API.yaml.
CREATE TYPE conversation_status AS ENUM (
    'waiting',
    'active',
    'closed'
);

-- Итог закрытого диалога. Совпадает с Conversation.resolution в API.yaml.
CREATE TYPE resolution_type AS ENUM (
    'operator',
    'knowledge-base',
    'unresolved'
);

-- Автор сообщения. Совпадает с Message.authorType в API.yaml.
CREATE TYPE message_author_type AS ENUM (
    'visitor',
    'operator',
    'system'
);

-- События аналитики из раздела 13 PRD.
CREATE TYPE analytics_event_type AS ENUM (
    'conversation_created',
    'conversation_taken',
    'message_sent',
    'conversation_closed',
    'rating_submitted'
);

-- ---------------------------------------------------------------------------
-- Операторы и сессии
-- ---------------------------------------------------------------------------

-- Учётные записи операторов. Создаются через POST /v1/operators; пароль хранится только
-- в виде Argon2id-хеша и никогда не возвращается клиенту.
CREATE TABLE operators (
    id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    email         text        NOT NULL,
    password_hash text        NOT NULL,
    display_name  text        NOT NULL,
    is_active     boolean     NOT NULL DEFAULT true,
    created_at    timestamptz NOT NULL DEFAULT now(),

    -- Почта нормализуется к нижнему регистру до вставки.
    CONSTRAINT uq_operators_email
        UNIQUE (email),
    CONSTRAINT ck_operators_email_normalized
        CHECK (email = lower(email)),
    CONSTRAINT ck_operators_email_length
        CHECK (char_length(email) BETWEEN 3 AND 254),
    CONSTRAINT ck_operators_email_shape
        CHECK (position('@' IN email) > 1),
    CONSTRAINT ck_operators_password_hash_length
        CHECK (char_length(password_hash) BETWEEN 20 AND 512),
    CONSTRAINT ck_operators_display_name
        CHECK (display_name = btrim(display_name)
               AND char_length(display_name) BETWEEN 1 AND 100)
);

-- Сессии операторов. Нужны для отзыва JWT: выход проставляет revoked_at,
-- после чего токен с этим sessionId считается недействительным.
CREATE TABLE operator_sessions (
    session_id  uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    operator_id uuid        NOT NULL,
    issued_at   timestamptz NOT NULL DEFAULT now(),
    expires_at  timestamptz NOT NULL,
    revoked_at  timestamptz,

    CONSTRAINT fk_operator_sessions_operator
        FOREIGN KEY (operator_id) REFERENCES operators (id)
        ON DELETE CASCADE,
    -- JWT действует 12 часов; точный TTL задаёт Application-слой.
    CONSTRAINT ck_operator_sessions_expires
        CHECK (expires_at > issued_at),
    CONSTRAINT ck_operator_sessions_revoked
        CHECK (revoked_at IS NULL OR revoked_at >= issued_at)
);

-- ---------------------------------------------------------------------------
-- Диалоги и доступ посетителя
-- ---------------------------------------------------------------------------

-- Диалог посетителя с поддержкой. lastMessage и queue не хранятся:
-- они вычисляются запросами к messages и conversations.
-- Повторное закрытие уже закрытого диалога не меняет resolution и closed_at;
-- это правило Application-слоя, а не триггера БД.
CREATE TABLE conversations (
    id                   uuid                PRIMARY KEY DEFAULT gen_random_uuid(),
    status               conversation_status NOT NULL DEFAULT 'waiting',
    resolution           resolution_type,
    assigned_operator_id uuid,
    source_url           text,
    created_at           timestamptz         NOT NULL DEFAULT now(),
    updated_at           timestamptz         NOT NULL DEFAULT now(),
    closed_at            timestamptz,

    CONSTRAINT fk_conversations_operator
        FOREIGN KEY (assigned_operator_id) REFERENCES operators (id)
        ON DELETE SET NULL,
    -- closed тогда и только тогда, когда заполнены resolution и closed_at.
    CONSTRAINT ck_conversations_closed_fields
        CHECK (
            (status = 'closed'
                AND resolution IS NOT NULL
                AND closed_at IS NOT NULL)
            OR
            (status <> 'closed'
                AND resolution IS NULL
                AND closed_at IS NULL)
        ),
    -- В active диалог уже назначен оператору, в waiting — ещё нет.
    -- Для closed assigned_operator_id может быть любым: история сохраняется.
    CONSTRAINT ck_conversations_assignment
        CHECK (
            (status = 'waiting' AND assigned_operator_id IS NULL)
            OR status = 'active' AND assigned_operator_id IS NOT NULL
            OR status = 'closed'
        ),
    CONSTRAINT ck_conversations_source_url
        CHECK (
            source_url IS NULL
            OR (char_length(source_url) <= 2048
                AND source_url ~ '^https?://')
        ),
    CONSTRAINT ck_conversations_timestamps
        CHECK (updated_at >= created_at
               AND (closed_at IS NULL OR closed_at >= created_at))
);

-- Непрозрачный visitorToken не хранится в открытом виде: только SHA-256.
-- Один токен на диалог, поэтому conversation_id одновременно PK и FK.
CREATE TABLE visitor_accesses (
    conversation_id uuid        PRIMARY KEY,
    token_hash      bytea       NOT NULL,
    created_at      timestamptz NOT NULL DEFAULT now(),

    CONSTRAINT fk_visitor_accesses_conversation
        FOREIGN KEY (conversation_id) REFERENCES conversations (id)
        ON DELETE CASCADE,
    CONSTRAINT uq_visitor_accesses_token_hash
        UNIQUE (token_hash),
    CONSTRAINT ck_visitor_accesses_token_hash
        CHECK (octet_length(token_hash) = 32)
);

-- ---------------------------------------------------------------------------
-- Сообщения и оценки
-- ---------------------------------------------------------------------------

-- Сообщения диалога. message_no — внутренний монотонный номер для
-- стабильной сортировки и after-пагинации; в API он не возвращается.
CREATE TABLE messages (
    id                 uuid                PRIMARY KEY DEFAULT gen_random_uuid(),
    conversation_id    uuid                NOT NULL,
    author_type        message_author_type NOT NULL,
    author_name        text                NOT NULL,
    author_operator_id uuid,
    body               text                NOT NULL,
    message_no         bigint              GENERATED ALWAYS AS IDENTITY,
    created_at         timestamptz         NOT NULL DEFAULT now(),

    CONSTRAINT fk_messages_conversation
        FOREIGN KEY (conversation_id) REFERENCES conversations (id)
        ON DELETE CASCADE,
    CONSTRAINT fk_messages_operator
        FOREIGN KEY (author_operator_id) REFERENCES operators (id)
        ON DELETE SET NULL,
    CONSTRAINT uq_messages_message_no
        UNIQUE (message_no),
    -- Только сообщение оператора связано с учётной записью оператора.
    CONSTRAINT ck_messages_operator_author
        CHECK ((author_type = 'operator') = (author_operator_id IS NOT NULL)),
    CONSTRAINT ck_messages_author_name
        CHECK (author_name = btrim(author_name)
               AND char_length(author_name) BETWEEN 1 AND 100),
    -- Текст хранится уже обрезанным по краям, длина 1–4000 символов.
    CONSTRAINT ck_messages_body
        CHECK (body = btrim(body)
               AND char_length(body) BETWEEN 1 AND 4000)
);

-- CSAT: одна оценка на диалог. Повторный PUT обновляет score, comment
-- и created_at (created_at := now()), поэтому отдельного суррогатного ключа
-- не требуется. Пустой комментарий нормализуется сервисом в NULL.
CREATE TABLE ratings (
    conversation_id uuid        PRIMARY KEY,
    score           smallint    NOT NULL,
    comment         text,
    created_at      timestamptz NOT NULL DEFAULT now(),

    CONSTRAINT fk_ratings_conversation
        FOREIGN KEY (conversation_id) REFERENCES conversations (id)
        ON DELETE CASCADE,
    CONSTRAINT ck_ratings_score
        CHECK (score BETWEEN 1 AND 5),
    CONSTRAINT ck_ratings_comment
        CHECK (comment IS NULL
               OR (comment = btrim(comment)
                   AND char_length(comment) BETWEEN 1 AND 500))
);

-- ---------------------------------------------------------------------------
-- База знаний
-- ---------------------------------------------------------------------------

-- Статьи публикуются из репозитория при деплое. search_vector — производный
-- атрибут для полнотекстового поиска; исходные текстовые поля остаются
-- источником истины.
CREATE TABLE knowledge_articles (
    id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    slug          text        NOT NULL,
    title         text        NOT NULL,
    summary       text        NOT NULL,
    url           text        NOT NULL,
    body_markdown text        NOT NULL,
    is_published  boolean     NOT NULL DEFAULT true,
    search_vector tsvector    GENERATED ALWAYS AS (
        to_tsvector(
            'russian',
            coalesce(title, '') || ' ' ||
            coalesce(summary, '') || ' ' ||
            coalesce(body_markdown, '')
        )
    ) STORED,
    updated_at    timestamptz NOT NULL DEFAULT now(),

    CONSTRAINT uq_knowledge_articles_slug
        UNIQUE (slug),
    CONSTRAINT ck_knowledge_articles_slug
        CHECK (slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'
               AND char_length(slug) <= 100),
    CONSTRAINT ck_knowledge_articles_title
        CHECK (title = btrim(title)
               AND char_length(title) BETWEEN 1 AND 200),
    CONSTRAINT ck_knowledge_articles_summary
        CHECK (summary = btrim(summary)
               AND char_length(summary) BETWEEN 1 AND 300),
    CONSTRAINT ck_knowledge_articles_url
        CHECK (char_length(url) <= 2048
               AND url ~ '^https?://'),
    CONSTRAINT ck_knowledge_articles_body
        CHECK (body_markdown = btrim(body_markdown)
               AND char_length(body_markdown) BETWEEN 1 AND 20000)
);

-- ---------------------------------------------------------------------------
-- Аналитика
-- ---------------------------------------------------------------------------

-- Журнал событий из раздела 13 PRD. Метрики считаются запросами,
-- отдельные агрегаты не хранятся. authorType для message_sent и resolution
-- для conversation_closed не дублируются: они восстанавливаются по
-- message_id и conversation_id. Открытие статьи в аналитику не пишется:
-- deflection rate считается по итогу закрытия knowledge-base.
CREATE TABLE analytics_events (
    id              bigint               GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    conversation_id uuid                 NOT NULL,
    event_type      analytics_event_type NOT NULL,
    operator_id     uuid,
    message_id      uuid,
    score           smallint,
    created_at      timestamptz          NOT NULL DEFAULT now(),

    CONSTRAINT fk_analytics_events_conversation
        FOREIGN KEY (conversation_id) REFERENCES conversations (id)
        ON DELETE CASCADE,
    CONSTRAINT fk_analytics_events_operator
        FOREIGN KEY (operator_id) REFERENCES operators (id)
        ON DELETE SET NULL,
    CONSTRAINT fk_analytics_events_message
        FOREIGN KEY (message_id) REFERENCES messages (id)
        ON DELETE SET NULL,
    -- Оценка пишется только вместе с rating_submitted и обязательна для него.
    CONSTRAINT ck_analytics_events_score
        CHECK ((event_type = 'rating_submitted') = (score IS NOT NULL)),
    CONSTRAINT ck_analytics_events_score_range
        CHECK (score IS NULL OR score BETWEEN 1 AND 5),
    -- Обязательные ссылки для событий, которые без них не имеют смысла.
    CONSTRAINT ck_analytics_events_message_required
        CHECK (event_type <> 'message_sent' OR message_id IS NOT NULL),
    CONSTRAINT ck_analytics_events_operator_required
        CHECK (event_type <> 'conversation_taken' OR operator_id IS NOT NULL)
);

-- ---------------------------------------------------------------------------
-- Идемпотентность
-- ---------------------------------------------------------------------------

-- Ответы на повторные запросы с тем же Idempotency-Key в течение 24 часов.
-- Сам ключ не хранится: первичный ключ — SHA-256-хеш значения в области актора
-- (для анонимного создания диалога — в области IP-адреса).
-- actor_id не имеет FK: для создания диалога посетитель ещё не имеет
-- conversationId, поэтому значение трактуется как оператор или диалог.
CREATE TABLE idempotency_records (
    key_hash        bytea       PRIMARY KEY,
    actor_id        uuid,
    request_hash    bytea       NOT NULL,
    response_status smallint    NOT NULL,
    response_body   jsonb       NOT NULL,
    created_at      timestamptz NOT NULL DEFAULT now(),
    expires_at      timestamptz NOT NULL,

    CONSTRAINT ck_idempotency_records_key_hash
        CHECK (octet_length(key_hash) = 32),
    CONSTRAINT ck_idempotency_records_request_hash
        CHECK (octet_length(request_hash) = 32),
    CONSTRAINT ck_idempotency_records_status
        CHECK (response_status BETWEEN 200 AND 599),
    -- TTL 24 часа задаёт Application-слой; здесь проверяется только порядок.
    CONSTRAINT ck_idempotency_records_expires
        CHECK (expires_at > created_at)
);

-- ---------------------------------------------------------------------------
-- Индексы
-- ---------------------------------------------------------------------------

-- Очередь FIFO: только waiting-диалоги в порядке создания.
CREATE INDEX ix_conversations_waiting
    ON conversations (created_at, id)
    WHERE status = 'waiting';

-- Активные диалоги конкретного оператора, свежие сверху.
CREATE INDEX ix_conversations_assigned
    ON conversations (assigned_operator_id, updated_at DESC)
    WHERE assigned_operator_id IS NOT NULL;

-- Все не-waiting диалоги в порядке последнего обновления (курсорная пагинация).
CREATE INDEX ix_conversations_updated
    ON conversations (updated_at DESC, id)
    WHERE status <> 'waiting';

-- Выдача сообщений диалога и after-пагинация по message_no.
CREATE INDEX ix_messages_conversation_no
    ON messages (conversation_id, message_no);

-- Проверка и отзыв сессий оператора.
CREATE INDEX ix_operator_sessions_operator
    ON operator_sessions (operator_id, expires_at DESC);

-- Полнотекстовый поиск по опубликованным статьям.
CREATE INDEX ix_knowledge_articles_search
    ON knowledge_articles USING gin (search_vector);

-- События конкретного диалога в хронологическом порядке.
CREATE INDEX ix_analytics_events_conversation
    ON analytics_events (conversation_id, created_at);

-- Ежедневная очистка просроченных ключей идемпотентности.
CREATE INDEX ix_idempotency_records_expires
    ON idempotency_records (expires_at);

-- ---------------------------------------------------------------------------
-- Служебные триггеры
-- ---------------------------------------------------------------------------

-- updated_at диалога меняется при любом UPDATE, включая добавление
-- сообщения и смену статуса.
CREATE FUNCTION touch_updated_at()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    NEW.updated_at := now();
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_conversations_touch
    BEFORE UPDATE ON conversations
    FOR EACH ROW
    EXECUTE FUNCTION touch_updated_at();

-- updated_at статьи меняется при повторном импорте из репозитория.
CREATE TRIGGER trg_knowledge_articles_touch
    BEFORE UPDATE ON knowledge_articles
    FOR EACH ROW
    EXECUTE FUNCTION touch_updated_at();

COMMIT;

-- ---------------------------------------------------------------------------
-- Регламентные правила, которые выполняет API (не DDL)
-- ---------------------------------------------------------------------------
-- * Диалог без сообщений и изменений статуса 7 дней закрывается системой
--   с resolution = 'unresolved' (PRD FR-29).
-- * Диалоги и связанные данные удаляются через 90 дней после closed_at.
-- * operator_sessions удаляются через 24 часа после expires_at.
-- * idempotency_records с истёкшим expires_at удаляются ежедневно.
-- * Статьи базы знаний импортируются из репозитория при деплое; API только
--   читает knowledge_articles и не создаёт статьи в runtime.
