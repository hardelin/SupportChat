# Чат техподдержки для сайта

Учебный проект курса «Технологии ИИ в разработке ПО»: чат техподдержки для сайта.
Посетитель открывает виджет на странице, отправляет первое сообщение и попадает в очередь
к оператору; оператор отвечает из веб-консоли.

**Ключевая идея:** живая поддержка прямо на странице сайта, без перехода в другой канал.

Дополнительные фичи:

* **подсказки из базы знаний** — виджет предлагает статьи по тексту вопроса,
  а диалог можно закрыть с итогом `knowledge-base`;
* **оценка качества поддержки (CSAT)** — после закрытия диалога посетитель ставит
  оценку от 1 до 5 и оставляет комментарий.

## Что сделано в лабораторной 1

| Артефакт | Файл | Что внутри |
| --- | --- | --- |
| PRD | [`PRD.md`](PRD.md) | Проблема, идея, дополнительные фичи, сценарии, функциональные и нефункциональные требования, модель состояний, риски |
| OpenAPI | [`API.yaml`](API.yaml) | OpenAPI 3.1, 2-й уровень зрелости REST, 11 методов, единый формат ошибок |
| Фронтенд | `frontend/` | React + TypeScript: форма отправки сообщения и список отправленных |
| Бэкенд (необязательная цель) | `src/ChatApi/` | ASP.NET Core Minimal API: создание диалога и отправка сообщения, без базы данных |

Демонстрационная версия реализует только те методы, которые нужны форме отправки.
Остальные методы из `API.yaml` появятся в следующих лабораторных.

## Что сделано в лабораторной 2

Архитектурная документация лежит в [`docs/`](docs/README.md) и описывает
целевую систему с PostgreSQL, а не только демонстрационный срез.

| Артефакт | Файл | Что внутри |
| --- | --- | --- |
| C4 Context | [`docs/c4/01-context.md`](docs/c4/01-context.md) | Посетитель, оператор, сайт, репозиторий базы знаний |
| C4 Container | [`docs/c4/02-container.md`](docs/c4/02-container.md) | Виджет, консоль, API, PostgreSQL, статический хостинг |
| C4 Component | [`docs/c4/03-component-api.md`](docs/c4/03-component-api.md) | Слои Presentation / Application / Data и компоненты API |
| C4 Code | [`docs/c4/04-code-classes.md`](docs/c4/04-code-classes.md) | Доменные классы, перечисления, интерфейсы репозиториев |
| Sequence: отправка | [`docs/c4/05-sequence-send-message.md`](docs/c4/05-sequence-send-message.md) | Посетитель отправляет сообщение |
| Sequence: получение | [`docs/c4/06-sequence-receive-message.md`](docs/c4/06-sequence-receive-message.md) | Оператор получает сообщения через polling |
| Sequence: база знаний | [`docs/c4/07-sequence-knowledge-base.md`](docs/c4/07-sequence-knowledge-base.md) | Подсказки из статей (Ф-1) |
| Sequence: CSAT | [`docs/c4/08-sequence-rating.md`](docs/c4/08-sequence-rating.md) | Оценка после закрытия диалога (Ф-2) |
| Логическая схема БД | [`docs/data/logical-schema.md`](docs/data/logical-schema.md) | Отношения, атрибуты, PK/UK/FK, индексы |
| Физическая схема БД | [`docs/data/physical-schema.sql`](docs/data/physical-schema.sql) | DDL для PostgreSQL 18 с комментариями |
| ADR | [`docs/adr/README.md`](docs/adr/README.md) | PostgreSQL, polling, слоистый бэкенд, visitorToken |

Ключевые решения: REST уровня 2, polling раз в 3 секунды, один экземпляр API,
PostgreSQL 18, явный SQL на Npgsql, анонимный `visitorToken` с хранением только
хеша и `Idempotency-Key` с хранением только хеша в течение 24 часов.

## Требования

* .NET 10 SDK: <https://dotnet.microsoft.com/en-us/download/dotnet/10.0>
* Node.js 20 или новее: <https://nodejs.org/> (проверить версию: `node --version`)

## Структура проекта

```text
├── API.yaml                 # OpenAPI 3.1: описание API
├── PRD.md                   # продуктовая спецификация
├── redocly.yaml             # настройки линтера OpenAPI
├── Chat.slnx                # solution для C#
├── docs/                    # архитектурная документация лабораторной 2
│   ├── README.md            # индекс документации и ключевые решения
│   ├── c4/                  # C4-диаграммы и sequence-диаграммы
│   ├── data/                # логическая и физическая схемы БД
│   └── adr/                 # архитектурные решения
├── src/
│   └── ChatApi/             # бэкенд: ASP.NET Core Minimal API
│       ├── Program.cs       # точка входа и методы API
│       ├── ChatService.cs   # приём сообщений и запись в лог
│       └── *Response.cs     # модели ответов
└── frontend/                # фронтенд: React + TypeScript, сборка Vite
    ├── src/App.tsx          # форма отправки и список сообщений
    ├── src/api/chat.ts      # типы и вызовы API
    └── vite.config.ts       # прокси /v1 на бэкенд
```

## Запуск бэкенда

```bash
# Из корня репозитория; бэкенд будет доступен на http://localhost:5000
dotnet run --project src/ChatApi/
```

Демо-бэкенд реализует два метода:

| Метод | Что делает |
| --- | --- |
| `POST /v1/conversations` | Создаёт диалог с первым сообщением и возвращает `visitorToken` |
| `POST /v1/conversations/{conversation-id}/messages` | Принимает сообщение и пишет его в лог |

Создать диалог:

```bash
curl -X POST http://localhost:5000/v1/conversations \
     -H "Content-Type: application/json" \
     -d '{"text": "Привет! Не приходит код подтверждения."}'
```

Ответ `201 Created`:

```json
{
  "conversation": {
    "id": "b1c18dad-9a62-4856-a7e7-616652032b97",
    "status": "waiting",
    "createdAt": "2026-10-30T14:51:35.9211357+00:00",
    "updatedAt": "2026-10-30T14:51:35.9211357+00:00",
    "lastMessage": {
      "text": "Привет! Не приходит код подтверждения.",
      "authorType": "visitor",
      "createdAt": "2026-10-30T14:51:35.9211357+00:00"
    }
  },
  "visitorToken": "6bd3561e0bf85bbaecfa9d158a2b6ce1973ef7dd33a0d8447e62fcde5f77100e"
}
```

Отправить сообщение в этот диалог (подставьте `id` из ответа):

```bash
CONVERSATION_ID=b1c18dad-9a62-4856-a7e7-616652032b97

curl -X POST "http://localhost:5000/v1/conversations/$CONVERSATION_ID/messages" \
     -H "Content-Type: application/json" \
     -H "Authorization: Bearer <visitorToken>" \
     -d '{"text": "Проверил папку «Спам», письма там нет."}'
```

Ответ `201 Created` содержит сообщение с `id` и `createdAt`.
В консоли бэкенда появится строка `info: ChatApi.ChatService[0] ...`.

Проверить ошибку валидации:

```bash
curl -i -X POST http://localhost:5000/v1/conversations \
     -H "Content-Type: application/json" \
     -d '{"text": "   "}'
```

Ответ `400 Bad Request`:

```json
{
  "code": "validation-error",
  "message": "Запрос не прошёл валидацию.",
  "details": [
    {
      "field": "text",
      "issue": "Текст сообщения не может быть пустым."
    }
  ]
}
```

## Запуск фронтенда

```bash
cd frontend/

# Установка зависимостей (выполняется один раз)
npm install

# Запуск dev-сервера Vite
npm run dev
```

Откройте <http://localhost:5173> и отправьте сообщение. Оно появится в списке,
а в консоли бэкенда — в логе.

Фронтенд отправляет запросы на относительные пути `/v1/...`, а dev-сервер Vite
проксирует их на `http://localhost:5000` (см. `frontend/vite.config.ts`).
Поэтому CORS не требуется, и код одинаково работает локально и в продакшене.

### Запуск фронтенда без бэкенда

Если бэкенд не запущен, форма покажет ошибку при отправке. Это ожидаемое поведение:
чтобы увидеть интерфейс, достаточно `npm run dev`.

## Сборка и проверки

```bash
# Бэкенд: сборка (анализаторы считают предупреждения ошибками)
dotnet build

# Фронтенд
cd frontend/
npm run lint          # ESLint
npm run format:check  # Prettier
npm run build         # проверка типов (tsc) и production-сборка
```

Проверка OpenAPI:

```bash
npx @redocly/cli lint API.yaml
```

## Как устроена демонстрация

* Диалог не сохраняется: база данных в лабораторной 1 не используется.
  Идентификаторы генерируются на каждый запрос, сообщения пишутся в лог.
* `visitorToken` возвращается в ответе на создание диалога, но демо-бэкенд его не проверяет.
* Фронтенд создаёт диалог при первом сообщении и затем отправляет следующие сообщения
  в этот же диалог. При перезагрузке страницы состояние сбрасывается.
* Текст сообщения в логе — особенность демо-версии. В production тексты сообщений
  в логи не попадают (см. PRD, раздел 11.3).

## Ссылки

* [PRD.md](PRD.md) — продуктовые требования и сценарии.
* [API.yaml](API.yaml) — полное описание API в формате OpenAPI 3.1.
* [docs/README.md](docs/README.md) — архитектура, C4-диаграммы, схемы БД и ADR.
