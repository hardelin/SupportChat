# Последовательность: подсказки из базы знаний (Ф-1)

**Сценарий:** после сообщения посетителя виджет запрашивает до трёх статей.
**Метод:** `GET /v1/knowledge-base/articles?query=<text>&limit=3`.
**Связанные требования:** FR-16, FR-17, FR-18.

```mermaid
sequenceDiagram
    autonumber
    actor Visitor as Посетитель
    participant Widget as Виджет
    participant API as API базы знаний
    participant Service as KnowledgeBaseService
    participant Repo as ArticleRepository
    participant DB as PostgreSQL

    Visitor->>Widget: Отправляет сообщение
    Widget->>API: GET /v1/knowledge-base/articles?query={text}&limit=3
    Note right of Widget: query — первые 500 символов текста
    API->>Service: SearchPublished(query, limit)
    Service->>Repo: SearchPublished(query, limit)
    Repo->>DB: SELECT ...<br/>WHERE is_published<br/>AND search_vector @@ plainto_tsquery('russian', :query)<br/>ORDER BY rank LIMIT :limit
    DB-->>Repo: строки
    Repo-->>Service: KnowledgeArticleSummary[]
    alt Статьи найдены
        Service-->>API: ArticleList
        API-->>Widget: 200 items
        Widget->>Visitor: Показать до трёх подсказок
        Visitor->>Widget: Открывает статью
        Widget->>Widget: Запомнить article_opened для выбора итога
    else Ничего не найдено или запрос короче 2 символов
        API-->>Widget: 200 items=[]
        Widget->>Widget: Скрыть блок подсказок
    end
    alt Ошибка API
        API-->>Widget: 4xx/5xx
        Widget->>Widget: Молча скрыть подсказки
    end
```

## Пояснения

* Поиск идёт по заголовку, краткому описанию и Markdown-тексту статьи через
  `search_vector`; нерелевантные статьи не возвращаются.
* `limit` по умолчанию 3, максимум 10; виджет запрашивает 3.
* Если после обрезки в тексте меньше 2 символов, виджет не делает запрос.
* Событие `article_opened` фиксируется виджетом; отдельного метода публичного
  API для него нет (PRD, раздел 13).
* Ошибка поиска не блокирует переписку: подсказки — вспомогательный блок.
