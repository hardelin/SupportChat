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
| Sequence: получение | [`docs/c4/06-sequence-receive-message.md`](docs/c4/06-sequence-receive-message.md) | Оператор получает сообщения (в лабораторной 5 заменено на SignalR) |
| Sequence: база знаний | [`docs/c4/07-sequence-knowledge-base.md`](docs/c4/07-sequence-knowledge-base.md) | Подсказки из статей (Ф-1) |
| Sequence: CSAT | [`docs/c4/08-sequence-rating.md`](docs/c4/08-sequence-rating.md) | Оценка после закрытия диалога (Ф-2) |
| Логическая схема БД | [`docs/data/logical-schema.md`](docs/data/logical-schema.md) | Отношения, атрибуты, PK/UK/FK, индексы |
| Физическая схема БД | [`docs/data/physical-schema.sql`](docs/data/physical-schema.sql) | DDL для PostgreSQL 18 с комментариями |
| ADR | [`docs/adr/README.md`](docs/adr/README.md) | PostgreSQL, realtime, слоистый бэкенд, visitorToken |

Ключевые решения: REST уровня 2, push-обновления через SignalR (в лабораторной 5),
один экземпляр API, PostgreSQL 18, явный SQL на Npgsql, анонимный `visitorToken`
с хранением только хеша и `Idempotency-Key` с хранением только хеша в течение
24 часов.

## Что сделано в лабораторной 3

Реализовано рабочее ядро сервиса: все 11 методов `API.yaml`, интерфейс посетителя
и консоль оператора, хранение данных в PostgreSQL. Обязательные задания выполнены
полностью; необязательные (feature request, журнал действий пользователя,
Docker-упаковка приложений) не выполнялись.

| Артефакт | Файл | Что внутри |
| --- | --- | --- |
| Схема БД | [`docs/data/physical-schema.sql`](docs/data/physical-schema.sql) | DDL встроен в бэкенд и применяется автоматически при первом запуске |
| Точка входа API | [`src/ChatApi/Program.cs`](src/ChatApi/Program.cs) | DI, JSON, middleware ошибок, инициализация БД, фоновые задачи |
| HTTP-методы | [`src/ChatApi/Presentation/ChatEndpoints.cs`](src/ChatApi/Presentation/ChatEndpoints.cs) | Все методы API, авторизация, лимиты, идемпотентность |
| Бизнес-логика | [`src/ChatApi/Application/ChatService.cs`](src/ChatApi/Application/ChatService.cs) | Диалоги, сообщения, очередь, закрытие, оценки |
| Доступ к данным | [`src/ChatApi/Data/`](src/ChatApi/Data/) | Репозитории на Npgsql и явном SQL |
| API-клиент | [`frontend/src/api/chat.ts`](frontend/src/api/chat.ts) | Типы и вызовы всех методов, единая обработка ошибок |
| Виджет посетителя | [`frontend/src/components/VisitorChat.tsx`](frontend/src/components/VisitorChat.tsx) | Очередь, сообщения, подсказки статей, закрытие, CSAT |
| Консоль оператора | [`frontend/src/components/OperatorConsole.tsx`](frontend/src/components/OperatorConsole.tsx) | Вход, очередь, фильтры, ответы, закрытие, оценки |
| PostgreSQL | [`docker-compose.yml`](docker-compose.yml) | Сервис PostgreSQL 18 для локального запуска |

Что умеет система:

* посетитель создаёт диалог, видит позицию в очереди и переписывается с оператором;
* оператор входит по email и паролю, видит очередь, берёт диалог в работу, отвечает
  и закрывает его с итогом;
* по тексту вопроса показываются статьи базы знаний, статью можно открыть в виджете;
* после закрытия посетитель ставит оценку CSAT, оператор видит её в карточке диалога;
* все сущности хранятся в PostgreSQL и переживают перезапуск бэкенда;
* повтор запроса с `Idempotency-Key` возвращает прежний ответ, не создавая дублей;
* ошибки возвращаются в едином формате `Error`, действуют ограничения частоты.

## Что сделано в лабораторной 4

Добавлены автоматические проверки качества: строгие анализаторы, модульные
и интеграционные тесты бэкенда, измерение покрытия кода тестами. Покрытие
по метрике line coverage — не менее 70%. Необязательные задания (порог
покрытия в сборке, Canon TDD, тесты фронтенда, e2e) не выполнялись.

| Артефакт | Файл | Что внутри |
| --- | --- | --- |
| Строгие анализаторы | [`Directory.Build.props`](Directory.Build.props) | `TreatWarningsAsErrors`, NetAnalyzers, Roslynator, StyleCop, xunit.analyzers |
| Модульные тесты | [`tests/ChatApi.Tests/Unit/`](tests/ChatApi.Tests/Unit/) | Валидация, курсоры, Argon2id, JWT, лимиты частоты, JSON, маппинг DTO |
| Интеграционные тесты | [`tests/ChatApi.Tests/Integration/`](tests/ChatApi.Tests/Integration/) | `WebApplicationFactory` + Testcontainers (PostgreSQL), сценарии API |
| Настройки покрытия | [`tests/tests.runsettings`](tests/tests.runsettings) | Coverlet, исключение тестового и сгенерированного кода |
| Скрипт отчёта | [`scripts/run-tests-with-coverage.ps1`](scripts/run-tests-with-coverage.ps1) | Запуск тестов, объединение данных, HTML-отчёт |
| Инструменты покрытия | [`.config/dotnet-tools.json`](.config/dotnet-tools.json) | `dotnet-coverage` и `reportgenerator` |
| Внутренний отчёт по метрикам | [`src/ChatApi/Presentation/MetricsReportCommand.cs`](src/ChatApi/Presentation/MetricsReportCommand.cs) | Метрики из раздела 3.2 PRD по сохранённым данным |

* интеграционные тесты запускают приложение в памяти и работают с настоящим
  PostgreSQL, который поднимается через Testcontainers;
* каждый тест получает свежий экземпляр приложения (и свежий `RateLimiter`),
  а схема БД пересоздаётся перед прогоном;
* если Docker недоступен, тесты можно направить на существующую базу
  переменной окружения `TEST_POSTGRES_CONNECTION`.

## Что сделано в лабораторной 5

Сервис упакован в контейнеры и подготовлен к работе под нагрузкой: единая
точка входа на порту `8080`, обновления доставляются по WebSocket через
SignalR, а чтение списков и сообщений переведено на курсорную пагинацию.

| Артефакт | Файл | Что внутри |
| --- | --- | --- |
| Compose-стек | [`docker-compose.yml`](docker-compose.yml) | PostgreSQL, бэкенд, фронтенд и nginx-gateway с лимитами и healthcheck |
| Dockerfile бэкенда | [`src/ChatApi/Dockerfile`](src/ChatApi/Dockerfile) | Multi-stage: SDK для сборки, ASP.NET Runtime, non-root, `curl` для healthcheck |
| Dockerfile фронтенда | [`frontend/Dockerfile`](frontend/Dockerfile) | Multi-stage: Node для сборки, nginx для статики |
| Маршрутизация | [`deploy/nginx/gateway.conf`](deploy/nginx/gateway.conf) | `/v1/`, `/hubs/`, `/health` → бэкенд, остальное → фронтенд |
| Realtime | [`src/ChatApi/Presentation/ChatHub.cs`](src/ChatApi/Presentation/ChatHub.cs) | SignalR-хаб `/hubs/chat`, группы диалога и операторов |
| Оптимизация чтения | [`src/ChatApi/Data/ConversationRepository.cs`](src/ChatApi/Data/ConversationRepository.cs) | Keyset-пагинация вместо `OFFSET`, индексы под сортировку |
| Скрипт нагрузки | [`scripts/load_simulation.py`](scripts/load_simulation.py) | Асинхронная симуляция посетителей и операторов, статистика статусов и латентности |
| Методика и результаты | [`docs/stress-test.md`](docs/stress-test.md) | Ограничения ресурсов, сценарии, итоги стресс-теста |

Ключевые изменения:

* фронтенд и бэкенд отдаются с одного адреса `http://localhost:8080`;
* все контейнеры ограничены по CPU и памяти и имеют healthcheck;
* Postgres получает не более 20 соединений, пул бэкенда — 10;
* новые сообщения и изменения диалогов приходят через `messageCreated`
  и `conversationChanged`, периодический polling удалён;
* список диалогов читается keyset-курсором без `OFFSET`, сообщения при
  открытии чата — только последние `limit`, а не вся история;
* интеграционные тесты по-прежнему запускают PostgreSQL через Testcontainers.

## Что сделано в лабораторной 6

Добавлены аутентификация и авторизация, секреты вынесены из репозитория,
закрыты риски OWASP Top 10 и риски разработки с ИИ-агентами.

| Артефакт | Файл | Что внутри |
| --- | --- | --- |
| Регистрация оператора | [`src/ChatApi/Application/OperatorRegistrationService.cs`](src/ChatApi/Application/OperatorRegistrationService.cs) | Нейтральный ответ, Argon2id, защита от перечисления пользователей |
| Вход и выход | [`src/ChatApi/Application/OperatorSessionService.cs`](src/ChatApi/Application/OperatorSessionService.cs) | Единое время ответа, хеш-заглушка, отзыв сессии, журнал событий |
| Защитные заголовки | [`src/ChatApi/Presentation/SecurityHeadersMiddleware.cs`](src/ChatApi/Presentation/SecurityHeadersMiddleware.cs) | CSP, `nosniff`, запрет встраивания, `no-store` для API |
| Настройки запуска | [`src/ChatApi/Program.cs`](src/ChatApi/Program.cs) | Без `Server`, лимит тела 64 КБ, условный `X-Forwarded-*` |
| Секреты | [`.env.example`](.env.example), [`scripts/generate-secrets.ps1`](scripts/generate-secrets.ps1) | Шаблон для разработчика, генерация паролей и ключа JWT |
| Проверка секретов | [`scripts/check-secrets.ps1`](scripts/check-secrets.ps1) | Сканирование дерева и предупреждение по истории git |
| Проверка зависимостей | [`scripts/check-dependencies.sh`](scripts/check-dependencies.sh) | `dotnet list package --vulnerable` и `npm audit` |
| Правила для агентов | [`AGENTS.md`](AGENTS.md) | Запрет секретов в промптах, проверка пакетов и сгенерированного кода |
| Модель угроз | [`docs/security.md`](docs/security.md) | OWASP Top 10, риски LLM/ASI и принятые меры |
| CI | [`.github/workflows/ci.yml`](.github/workflows/ci.yml) | Сборка, форматирование, тесты, линтеры, аудит зависимостей, сканер секретов |

Ключевые изменения:

* оператор может зарегистрироваться, войти и выйти; пароль хранится только
  в виде Argon2id-хеша, а сессия отзывается при выходе;
* регистрация и вход не позволяют определить, существует ли учётная запись:
  ответы нейтральны, а время проверки пароля выровнено;
* база знаний больше не публична: статьи доступны только посетителю или
  оператору с действующим токеном;
* пароли БД и seed-оператора приходят из `.env`, ключ JWT — из Docker secret;
  в `appsettings.json` и compose нет учётных данных по умолчанию;
* включены строгие заголовки безопасности, лимит тела запроса, отключён
  заголовок `Server`, а nginx не пишет query string с токеном SignalR в лог;
* добавлены политика и скрипты для безопасной работы ИИ-агентов с кодом,
  зависимостями и секретами.

### Внутренний отчёт по метрикам

FR-27 требует считать метрики из раздела 3.2 PRD и отдавать их внутреннему
отчёту без публичного API. Отчёт строится отдельной командой бэкенда:

```bash
dotnet run --project src/ChatApi -- \
  --metrics-report --from 2026-11-01 --to 2026-11-30
```

По умолчанию берутся последние 30 дней, а результат пишется в
`metrics-report.json`. Опция `--output -` выводит JSON в stdout, `--output
path/to/report.json` задаёт другой файл. В отчёт попадают активные диалоги,
длина очереди, deflection rate, CSAT, доля оценок, среднее время первого
ответа и его p95. HTTP-метода для метрик нет.

## Требования

* .NET 10 SDK: <https://dotnet.microsoft.com/en-us/download/dotnet/10.0>
* Node.js 20 или новее: <https://nodejs.org/> (проверить версию: `node --version`)
* Docker с Compose: <https://www.docker.com/products/docker-desktop/> — для PostgreSQL;
  можно использовать и локальный PostgreSQL 18 с параметрами из строки подключения.

## Запуск

### 1. Весь стек в Docker

```bash
# Из корня репозитория: создаёт .env и secrets/jwt-signing-key.pem
# (Windows)
./scripts/generate-secrets.ps1
# (Linux/macOS)
./scripts/generate-secrets.sh

# Соберёт образы и поднимет все контейнеры
docker compose up --build
```

Скрипт создаёт случайные пароли PostgreSQL и seed-оператора и приватный ключ
JWT. Без `.env` и файла ключа `docker compose` не запустится: значения по
умолчанию для секретов намеренно отсутствуют. Шаблон без секретов —
[`.env.example`](.env.example).

Откройте <http://localhost:8080>: nginx-gateway отдаёт статический фронтенд,
а запросы `/v1/`, `/hubs/` и `/health` проксирует в бэкенд. Портов, кроме
`8080`, на хост не публикуется.

Проверить состояние контейнеров и healthcheck:

```bash
docker compose ps
```

Остановить стек:

```bash
docker compose down
```

Шаги 2–4 ниже описывают локальный запуск без контейнеров — он удобен для
разработки. В этом режиме БД поднимается отдельным compose-сервисом, а
фронтенд проксирует `/v1`, `/hubs` и `/health` на `http://localhost:5000`.

### 2. PostgreSQL

```bash
# Из корня репозитория
docker compose up -d postgres
```

`docker-compose.yml` создаёт базу и пользователя из `.env`. Пароль задаётся
переменной `POSTGRES_PASSWORD` и не имеет значения по умолчанию. Если `.env`
ещё нет, выполните `scripts/generate-secrets.ps1` (или `.sh`). Данные хранятся
в томе `pgdata`. Для PostgreSQL 18 том монтируется в `/var/lib/postgresql` —
именно этот каталог официальный образ использует как корень кластера.

Проверить готовность:

```bash
docker compose ps postgres
```

### 3. Бэкенд

Строка подключения не хранится в `appsettings.json`. Задайте её переменной
окружения или через user secrets:

```bash
# Из корня репозитория; API будет доступно на http://localhost:5000
# Пароль возьмите из .env (POSTGRES_PASSWORD).
ConnectionStrings__SupportChat="Host=localhost;Port=5432;Database=support_chat;Username=support_chat;Password=<из .env>;Maximum Pool Size=20" \
  dotnet run --project src/ChatApi/
```

В PowerShell:

```powershell
$env:ConnectionStrings__SupportChat = "Host=localhost;Port=5432;Database=support_chat;Username=support_chat;Password=<из .env>;Maximum Pool Size=20"
dotnet run --project src/ChatApi/
```

При первом запуске бэкенд:

1. ждёт доступности PostgreSQL (до 20 попыток с интервалом 2 секунды);
2. проверяет наличие таблицы `support_chat.conversations`;
3. если схемы нет — выполняет встроенный `docs/data/physical-schema.sql`;
4. создаёт пять статей базы знаний (повторно не дублирует);
5. создаёт оператора только если задан `Seed__OperatorPassword`; иначе
   учётную запись можно создать через форму регистрации в консоли;
6. создаёт ключ подписи JWT в `src/ChatApi/keys/jwt-signing-key.pem`
   (каталог `keys/` исключён из Git), если не задан `Jwt__KeyPath`.

Пароль seed-оператора в репозитории отсутствует. Для локального запуска его
можно задать так:

```bash
Seed__OperatorPassword="<придумайте пароль от 8 символов>" \
  dotnet run --project src/ChatApi/
```

Отдельная команда создаёт ключ JWT для Docker secret:

```bash
dotnet run --project src/ChatApi/ -- --generate-jwt-key secrets/jwt-signing-key.pem
```

### 4. Фронтенд

```bash
cd frontend/

# Установка зависимостей (выполняется один раз)
npm install

# Запуск dev-сервера Vite
npm run dev
```

Откройте <http://localhost:5173>. Вверху страницы переключаются два режима:

* **Посетитель** — виджет чата;
* **Консоль оператора** — вход и рабочее место оператора
  (также открывается по адресу <http://localhost:5173/#operator>).

Фронтенд отправляет запросы на относительные пути `/v1/...` и подключается
к хабу `/hubs/chat`, а dev-сервер Vite проксирует `/v1`, `/hubs` и `/health`
на `http://localhost:5000` (см. `frontend/vite.config.ts`).
Поэтому CORS не требуется.

## Методы API

| Метод | Путь | Доступ | Назначение |
| --- | --- | --- | --- |
| `POST` | `/v1/conversations` | анонимно | Создать диалог и первое сообщение |
| `GET` | `/v1/conversations` | оператор | Список диалогов с фильтрами и курсором |
| `GET` | `/v1/conversations/{id}` | посетитель, оператор | Состояние диалога и очередь |
| `PATCH` | `/v1/conversations/{id}` | посетитель, оператор | Взять в работу или закрыть |
| `GET` | `/v1/conversations/{id}/messages` | посетитель, оператор | Сообщения, параметр `after` |
| `POST` | `/v1/conversations/{id}/messages` | посетитель, оператор | Отправить сообщение |
| `PUT` | `/v1/conversations/{id}/rating` | посетитель | Поставить оценку CSAT |
| `GET` | `/v1/knowledge-base/articles` | посетитель, оператор | Поиск статей по тексту |
| `GET` | `/v1/knowledge-base/articles/{id}` | посетитель, оператор | Полная статья |
| `POST` | `/v1/operators` | анонимно | Регистрация оператора (нейтральный `202`) |
| `POST` | `/v1/operator-sessions` | анонимно | Вход оператора |
| `DELETE` | `/v1/operator-sessions/{id}` | оператор | Выход и отзыв сессии |

Особенности:

* `visitorToken` возвращается один раз при создании диалога; в базе хранится
  только его SHA-256-хеш;
* JWT оператора подписывается RS256 и дополнительно проверяется по активной
  сессии в таблице `operator_sessions`;
* `Idempotency-Key` (UUID) принимается методами создания диалога и сообщения;
  ключ действует в области актора (для анонимного создания — в области IP),
  повтор с тем же телом возвращает сохранённый ответ, с другим телом — `409`;
* лимиты: 5 новых диалогов в минуту с IP, 20 сообщений в минуту на диалог,
  10 попыток входа и 3 регистрации в минуту с IP;
* пароль оператора — от 8 до 128 символов; ответы регистрации и входа не
  раскрывают, существует ли учётная запись;
* база знаний, диалоги, сообщения и оценки требуют токен; без токена
  доступны только создание диалога, регистрация, вход и `/health`;
* список диалогов постраничный: курсор keyset, без `OFFSET`; ожидающие
  диалоги идут по возрастанию времени создания, остальные — по убыванию
  времени обновления;
* сообщения отдаются по `after` (id последнего известного сообщения);
  без `after` возвращаются последние `limit` сообщений, а не вся история;
* изменения приходят по WebSocket через SignalR: `messageCreated` с новым
  сообщением и `conversationChanged` с id изменившегося диалога.

Служебный endpoint `GET /health` проверяет соединение с PostgreSQL и
используется healthcheck-ами контейнеров. Хаб обновлений — `/hubs/chat`.

Полное описание — в [`API.yaml`](API.yaml).

## Проверка сценариев вручную

1. Запустите PostgreSQL, бэкенд и фронтенд.
2. В режиме **Посетитель** отправьте вопрос, например
   «Не приходит код подтверждения на почту».
   Появятся подсказки из базы знаний, а в шапке — статус «Ожидает оператора».
3. Откройте **Консоль оператора**. Если учётной записи ещё нет, нажмите
   «Создать аккаунт», заполните email, имя и пароль и войдите.
   Диалог виден в очереди с фильтром «В очереди».
4. Нажмите «Взять в работу», отправьте ответ.
   У посетителя сразу появится ответ оператора — обновление приходит по WebSocket.
5. В консоли нажмите «Закрыть диалог» и выберите итог «Вопрос решён».
6. У посетителя появится форма оценки: поставьте 5 звёзд и комментарий.
7. Оценка отображается в карточке диалога у оператора.
8. Остановите и снова запустите бэкенд: диалог, сообщения, итог и оценка
   остаются на месте.
9. Проверьте подсказку: откройте статью в виджете и закройте диалог с итогом
   «Помогла статья» (итог `knowledge-base` доступен только посетителю).

## Структура проекта

```text
├── API.yaml                 # OpenAPI 3.1: описание API
├── PRD.md                   # продуктовая спецификация
├── AGENTS.md                # правила безопасной работы ИИ-агентов
├── .env.example             # шаблон переменных окружения без секретов
├── docker-compose.yml       # полный стек: PostgreSQL, backend, frontend, gateway
├── .dockerignore            # исключения для контекста сборки
├── redocly.yaml             # настройки линтера OpenAPI
├── Chat.slnx                # solution для C#
├── .github/
│   └── workflows/ci.yml     # сборка, тесты, линтеры, аудит и сканер секретов
├── .config/
│   └── dotnet-tools.json    # инструменты покрытия (dotnet-coverage, reportgenerator)
├── deploy/
│   └── nginx/gateway.conf   # единая точка входа и маршрутизация на порту 8080
├── docs/                    # архитектурная документация
│   ├── README.md            # индекс документации и ключевые решения
│   ├── security.md          # OWASP Top 10, риски LLM/ASI и меры защиты
│   ├── c4/                  # C4-диаграммы и sequence-диаграммы
│   ├── data/                # логическая и физическая схемы БД
│   ├── adr/                 # архитектурные решения
│   └── stress-test.md       # методика и результаты стресс-теста
├── src/
│   └── ChatApi/             # бэкенд: ASP.NET Core Minimal API
│       ├── Program.cs       # DI, middleware, инициализация БД, SignalR
│       ├── Dockerfile       # multi-stage образ, non-root, healthcheck
│       ├── Domain/          # доменные модели, перечисления, валидация
│       ├── Data/            # репозитории на Npgsql
│       ├── Application/     # сценарии, JWT, Argon2id, лимиты, обслуживание
│       ├── Presentation/    # DTO, endpoints, ChatHub, middleware ошибок
│       ├── Serialization/   # настройки JSON и формат дат
│       └── appsettings.json # несекретные настройки (без строки подключения)
├── tests/
│   ├── ChatApi.Tests/       # xUnit: модульные и интеграционные тесты
│   └── tests.runsettings    # настройки Coverlet для отчёта о покрытии
├── scripts/
│   ├── generate-secrets.ps1 # .env и ключ JWT для локального запуска
│   ├── check-secrets.sh     # сканирование секретов в дереве и истории
│   ├── check-dependencies.sh # уязвимые зависимости .NET и npm
│   ├── load_simulation.py   # асинхронная симуляция нагрузки
│   ├── requirements.txt     # зависимости скрипта нагрузки (aiohttp)
│   └── run-tests-with-coverage.ps1 # тесты и HTML-отчёт о покрытии
└── frontend/                # фронтенд: React + TypeScript, сборка Vite
    ├── Dockerfile           # multi-stage: сборка Vite и раздача nginx
    ├── nginx.conf           # статика и SPA-фолбэк
    ├── src/App.tsx          # переключение режимов
    ├── src/api/chat.ts      # типы и вызовы API
    ├── src/api/realtime.ts  # клиент SignalR
    ├── src/components/      # VisitorChat и OperatorConsole
    └── vite.config.ts       # прокси /v1, /hubs и /health на бэкенд
```

## Симуляция нагрузки

```bash
# Зависимости скрипта (Python 3.10+)
python -m pip install -r scripts/requirements.txt

# 40 посетителей и 2 оператора в течение 10 минут
python scripts/load_simulation.py \
  --base-url http://localhost:8080 \
  --users 40 --interval 4 --duration 600 --operators 2 \
  --operator-password "<пароль оператора>"
```

Скрипт асинхронный: посетители создают диалоги, переписываются и читают
историю, операторы периодически запрашивают список и сообщения. В конце
печатается сводка по статусам, ошибкам, пропускной способности и перцентилям
латентности. Параметры `--users`, `--interval`, `--duration` и `--ramp-up`
задают интенсивность и длительность. Методика, лимиты контейнеров и
результаты прогонов описаны в [`docs/stress-test.md`](docs/stress-test.md).

## Сборка и проверки

```bash
# Бэкенд: сборка (анализаторы считают предупреждения ошибками)
dotnet build

# Бэкенд: проверка автоформатирования (dotnet format + .editorconfig)
dotnet format --verify-no-changes

# Бэкенд: все тесты (модульные и интеграционные)
dotnet test

# Только модульные тесты — без Docker и PostgreSQL
dotnet test --filter "FullyQualifiedName~ChatApi.Tests.Unit"

# Фронтенд
cd frontend/
npm run lint          # ESLint
npm run format:check  # Prettier
npm run build         # проверка типов (tsc) и production-сборка
```

Интеграционным тестам нужен PostgreSQL. По умолчанию Testcontainers поднимает
контейнер `postgres:18-alpine`, поэтому достаточно запущенного Docker. Если
Docker недоступен, укажите строку подключения к существующей базе:

```powershell
$env:TEST_POSTGRES_CONNECTION="Host=localhost;Port=5432;Database=support_chat;Username=support_chat;Password=<из .env>"
dotnet test
```

Дополнительные проверки безопасности:

```bash
# Секреты в текущем дереве; история git проверяется с предупреждением
bash scripts/check-secrets.sh

# Уязвимые зависимости .NET и npm
bash scripts/check-dependencies.sh
```

Обе проверки встроены в GitHub Actions вместе со сборкой, форматированием,
тестами и линтерами (см. [`.github/workflows/ci.yml`](.github/workflows/ci.yml)).

### HTML-отчёт о покрытии кода тестами

```powershell
# Из корня репозитория: восстановить инструменты из манифеста
dotnet tool restore

# Запустить тесты и собрать отчёт
./scripts/run-tests-with-coverage.ps1
```

Если политика выполнения PowerShell блокирует запуск скрипта, вызовите его так:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-tests-with-coverage.ps1
```

Скрипт прогоняет все тесты, объединяет данные Coverlet и генерирует отчёт по
пути `tests/coverage-report/index.html`. Итоговое покрытие по метрике line
coverage — не менее 70% (в текущей версии около 94%); тестовый проект и
сгенерированный код исключены из измерения файлом `tests/tests.runsettings`.

Проверка OpenAPI:

```bash
npx @redocly/cli lint API.yaml
```

## Ограничения учебной реализации

* API рассчитан на один экземпляр: лимиты частоты, группы SignalR и очередь
  хранятся в памяти процесса, а не в Redis. Горизонтальное масштабирование
  потребует общего хранилища и backplane для SignalR.
* Обновления доставляются по WebSocket через SignalR; периодического polling
  в клиентах больше нет.
* Бэкенд доверяет заголовкам `X-Forwarded-*` только при
  `ReverseProxy__Enabled=true` (так настроен compose). При прямом запуске без
  прокси заголовки игнорируются, чтобы клиент не мог подменить IP и обойти лимиты.
* Нет загрузки файлов, интеграции с внешней базой знаний и отправки email.
* Необязательные задания лабораторной 3 (feature request, журнал действий
  пользователя) не выполнялись; Docker-упаковка и маршрутизация выполнены
  в лабораторной 5.

## Ссылки

* [PRD.md](PRD.md) — продуктовые требования и сценарии.
* [API.yaml](API.yaml) — полное описание API в формате OpenAPI 3.1.
* [docs/README.md](docs/README.md) — архитектура, C4-диаграммы, схемы БД и ADR.
