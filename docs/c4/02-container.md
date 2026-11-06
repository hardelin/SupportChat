# C4: контейнеры

**Уровень:** Container. **Цель:** показать единицы развёртывания и протоколы
между ними. Виджет и консоль — два клиента одного API; база данных одна.

## Диаграмма

```mermaid
C4Container
    title Support Chat — контейнеры

    Person(visitor, "Посетитель", "Пользователь сайта")
    Person(operator, "Оператор", "Сотрудник поддержки")

    System_Ext(site, "Сайт компании", "Страница с виджетом")
    System_Ext(knowledgeBaseRepo, "Репозиторий базы знаний", "Markdown-статьи")

    Container(staticHost, "Статический хостинг", "Nginx / CDN", "Отдаёт JS, CSS и HTML виджета и консоли.")
    Container(widget, "Виджет посетителя", "React + TypeScript", "Встраиваемый чат: создание диалога, переписка, подсказки, оценка.")
    Container(console, "Консоль оператора", "React + TypeScript", "Очередь, карточка диалога, ответы и закрытие.")
    Container(api, "Support Chat API", "ASP.NET Core / .NET 10", "REST API, аутентификация, бизнес-правила, polling и фоновые задачи.")
    ContainerDb(db, "PostgreSQL 18", "PostgreSQL", "Диалоги, сообщения, оценки, сессии, статьи, идемпотентность, события.")

    Rel(visitor, site, "Открывает страницу")
    Rel(site, widget, "Загружает скрипт виджета")
    Rel(visitor, widget, "Пишет и читает сообщения")
    Rel(operator, console, "Работает в браузере")
    Rel(widget, api, "HTTPS / JSON", "REST, Bearer visitorToken")
    Rel(console, api, "HTTPS / JSON", "REST, Bearer JWT")
    Rel(staticHost, widget, "Отдаёт статические файлы", "HTTPS")
    Rel(staticHost, console, "Отдаёт статические файлы", "HTTPS")
    Rel(api, db, "Npgsql / SQL", "TCP 5432")
    Rel(knowledgeBaseRepo, api, "Публикует статьи при деплое", "CI/CD")
```

## Контейнеры

| Контейнер | Технология | Ответственность | Масштабирование |
| --- | --- | --- | --- |
| Виджет посетителя | React + TypeScript, Vite | Создание диалога, отправка и polling сообщений, статус и очередь, подсказки, CSAT | Статика, кэшируется CDN |
| Консоль оператора | React + TypeScript, Vite | Вход, очередь, фильтры, карточка диалога, ответ, закрытие, просмотр оценки | Статика, кэшируется CDN |
| Статический хостинг | Nginx или CDN | Выдача SPA; HTTPS и кэширование | Горизонтально, без состояния |
| Support Chat API | ASP.NET Core, .NET 10 | REST-контракт, JWT и `visitorToken`, лимиты, транзакции, фоновые задачи | Один экземпляр в MVP |
| PostgreSQL 18 | PostgreSQL | Долговременное хранение и полнотекстовый поиск статей | Один экземпляр в MVP, резервные копии |

## Протоколы и потоки

* Виджет и консоль используют только HTTPS и JSON; базовый путь `/v1`.
* Аутентификация — заголовок `Authorization: Bearer <token>`: непрозрачный
  `visitorToken` у посетителя, JWT у оператора.
* Новые сообщения и состояние диалога доставляются polling-запросами:
  `GET /v1/conversations/{conversation-id}/messages?after=...` и
  `GET /v1/conversations/{conversation-id}`.
* API — единственный владелец базы; клиенты не обращаются к PostgreSQL напрямую.
* Статьи базы знаний импортируются в `knowledge_articles` при деплое; в runtime
  API читает их из PostgreSQL.

## Что не показано на уровне контейнеров

* Отдельный брокер сообщений, Redis и очередь задач не нужны для 50
  одновременных диалогов.
* Фоновые задачи (автозакрытие через 7 дней и очистка данных) выполняются внутри
  процесса API; отдельный worker не выделяется.
* WAF, балансировщик и CDN считаются инфраструктурой эксплуатации и не входят
  в логическую модель MVP.

## Связь с другими уровнями

* Компоненты API — [`03-component-api.md`](03-component-api.md).
* Схема данных — [`../data/logical-schema.md`](../data/logical-schema.md).
