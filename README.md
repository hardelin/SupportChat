# Чат техподдержки для сайта

Виджет чата для посетителей сайта: человек задаёт вопрос прямо на странице и попадает
в очередь к оператору поддержки, не переходя в почту или мессенджер. Оператор отвечает
из веб-консоли. Дополнительно виджет предлагает статьи базы знаний по тексту вопроса
и после закрытия диалога просит оценить качество поддержки (CSAT).

Стек: ASP.NET Core (.NET 10), PostgreSQL 18, React + TypeScript, Docker Compose.

## Необходимые инструменты

* .NET 10 SDK;
* Node.js 20 или новее;
* Docker с Compose;
* Python 3.10 или новее;
* PowerShell 7.

## Запуск

### Весь стек

```bash
bash scripts/generate-secrets.sh
docker compose up --build
```

Откройте <http://localhost:8080> — виджет посетителя, <http://localhost:8080/#operator> —
консоль оператора. Демо-оператор: `anna.petrova@example.com`, пароль — значение
`OPERATOR_SEED_PASSWORD` из `.env`.

Проверено в Google Chrome.

### Режим разработки

PostgreSQL запускается в Docker, бэкенд и фронтенд — на хосте.

```bash
bash scripts/generate-secrets.sh
set -a; . ./.env; set +a
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d postgres

ConnectionStrings__SupportChat="Host=localhost;Port=5432;Database=${POSTGRES_DB};Username=${POSTGRES_USER};Password=${POSTGRES_PASSWORD}" \
Jwt__KeyPath="$(pwd)/secrets/jwt-signing-key.pem" \
Seed__OperatorEmail="${OPERATOR_SEED_EMAIL}" \
Seed__OperatorDisplayName="${OPERATOR_SEED_DISPLAY_NAME}" \
Seed__OperatorPassword="${OPERATOR_SEED_PASSWORD}" \
dotnet run --project src/ChatApi
```

В другом терминале:

```bash
cd frontend
npm ci
npm run dev
```

Откройте <http://localhost:5173> — виджет посетителя, <http://localhost:5173/#operator> —
консоль оператора.

Сборка, тесты с покрытием и линтеры:

```bash
dotnet build Chat.slnx -c Release -warnaserror
dotnet format Chat.slnx --verify-no-changes
pwsh -File scripts/run-tests-with-coverage.ps1

cd frontend
npm ci
npm run lint
npm run format:check
npm run build
```

HTML-отчёт о покрытии: `tests/coverage-report/index.html`.

## Стресс-тест

Запустите стек основным способом, затем:

```bash
set -a; . ./.env; set +a
python3 -m venv .venv
. .venv/bin/activate
pip install -r scripts/requirements.txt
python scripts/load_simulation.py \
  --base-url http://localhost:8080 \
  --operator-email "$OPERATOR_SEED_EMAIL" \
  --operator-password "$OPERATOR_SEED_PASSWORD" \
  --users 40 --interval 4 --duration 600 --operators 2
```

## Мониторинг

Стек поднимает Prometheus, Grafana, cAdvisor и postgres_exporter вместе с
приложением. Grafana: <http://localhost:3000>, логин и пароль —
`GRAFANA_ADMIN_USER` и `GRAFANA_ADMIN_PASSWORD` из `.env`. В папке Support Chat
один дашборд «Обзор»: бизнес-показатели (созданные и активные обращения,
очередь, операторы онлайн, подключения SignalR и качество поддержки за 30
дней), золотые сигналы API, сервер PostgreSQL (соединения к `max_connections`,
активные и ожидающие запросы, rollback и deadlock), пул соединений Npgsql,
процесс .NET и загрузка контейнеров к лимитам с долей throttled периодов.
Стресс-тест наблюдайте на тех же панелях дашборда «Обзор».

Prometheus доступен только на loopback: <http://localhost:9090>. Пароль
Grafana создаётся `scripts/generate-secrets.*`.
