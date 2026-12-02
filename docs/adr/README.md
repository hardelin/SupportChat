# Архитектурные решения (ADR)

Каждое решение фиксирует контекст, выбор, последствия и альтернативы.
Статус `Принято` означает, что решение действует в целевой архитектуре
лабораторной 2.

| ADR | Решение | Статус |
| --- | --- | --- |
| [`0001-postgresql.md`](0001-postgresql.md) | PostgreSQL 18 как единственная СУБД | Принято |
| [`0002-polling-instead-of-websocket.md`](0002-polling-instead-of-websocket.md) | Polling вместо WebSocket для доставки сообщений | Заменено 0005 |
| [`0003-layered-backend.md`](0003-layered-backend.md) | Слоистый бэкенд Presentation / Application / Data | Принято |
| [`0004-visitor-token-and-idempotency.md`](0004-visitor-token-and-idempotency.md) | visitorToken и Idempotency-Key | Принято |
| [`0005-realtime-and-keyset-pagination.md`](0005-realtime-and-keyset-pagination.md) | SignalR и keyset-пагинация вместо polling и `OFFSET` | Принято |

## Связь с документацией

* Контекст и требования — [`../../PRD.md`](../../PRD.md).
* Контракт API — [`../../API.yaml`](../../API.yaml).
* C4-диаграммы — [`../c4/`](../c4/).
* Схема данных — [`../data/logical-schema.md`](../data/logical-schema.md)
  и [`../data/physical-schema.sql`](../data/physical-schema.sql).
