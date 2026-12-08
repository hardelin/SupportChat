# C4: контейнеры

**Уровень:** Container. **Цель:** показать единицы развёртывания и протоколы
между ними. Виджет и консоль — два клиента одного API; база данных одна.

> **Актуальность:** с лабораторной 5 контейнеры упакованы в docker-compose,
> наружу опубликован только nginx-gateway, а обновления доставляются через
> SignalR. Диаграмма ниже описывает целевую архитектуру лабораторной 2.

## Диаграмма

```mermaid
flowchart TB
    visitor["Посетитель<br/><em>пользователь сайта</em>"]
    operator["Оператор<br/><em>сотрудник поддержки</em>"]
    site["Сайт компании<br/><em>внешняя система</em>"]
    kb["Репозиторий базы знаний<br/><em>Markdown-статьи</em>"]

    subgraph support["Support Chat"]
        direction TB
        host["Статический хостинг<br/><em>Nginx / CDN</em>"]
        widget["Виджет посетителя<br/><em>React + TypeScript</em>"]
        console["Консоль оператора<br/><em>React + TypeScript</em>"]
        api["Support Chat API<br/><em>ASP.NET Core / .NET 10</em>"]
        db[("PostgreSQL 18<br/><em>все данные</em>")]
    end

    visitor -->|"открывает"| site
    site -->|"загружает"| widget
    visitor -->|"пишет, читает"| widget
    operator -->|"работает"| console
    host -->|"статика"| widget
    host -->|"статика"| console
    widget -->|"HTTPS / JSON"| api
    console -->|"HTTPS / JSON"| api
    api -->|"Npgsql"| db
    kb -->|"публикует статьи"| api

    classDef person fill:#08427b,stroke:#052e56,color:#fff
    classDef external fill:#8c8c8c,stroke:#5f5f5f,color:#fff
    classDef container fill:#438dd5,stroke:#2e6295,color:#fff
    classDef database fill:#2b5b84,stroke:#1d3f5c,color:#fff
    class visitor,operator person
    class site,kb external
    class host,widget,console,api container
    class db database
```

## Контейнеры

| Контейнер | Технология | Ответственность | Масштабирование |
| --- | --- | --- | --- |
| Виджет посетителя | React + TypeScript, Vite | Создание диалога, отправка и получение сообщений по SignalR, статус и очередь, подсказки, CSAT | Статика, кэшируется CDN |
| Консоль оператора | React + TypeScript, Vite | Вход, очередь, фильтры, карточка диалога, ответ, закрытие, просмотр оценки | Статика, кэшируется CDN |
| Статический хостинг | Nginx или CDN | Выдача SPA; HTTPS и кэширование | Горизонтально, без состояния |
| Support Chat API | ASP.NET Core, .NET 10 | REST-контракт, JWT и `visitorToken`, лимиты, транзакции, фоновые задачи | Один экземпляр в MVP |
| PostgreSQL 18 | PostgreSQL | Долговременное хранение и полнотекстовый поиск статей | Один экземпляр в MVP, резервные копии |

## Протоколы и потоки

* Виджет и консоль используют только HTTPS и JSON; базовый путь `/v1`.
* Аутентификация — заголовок `Authorization: Bearer <token>`: непрозрачный
  `visitorToken` у посетителя, JWT у оператора.
* Новые сообщения и состояние диалога доставляются через SignalR-хаб
  `/hubs/chat`; после переподключения клиент перечитывает состояние и сообщения
  через REST (`GET /v1/conversations/{conversation-id}` и `.../messages?after=...`).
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
