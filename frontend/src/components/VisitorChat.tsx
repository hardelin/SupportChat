import { useEffect, useRef, useState, type FormEvent } from 'react'
import {
  ApiError,
  createConversation,
  errorMessage,
  getArticle,
  getConversation,
  listMessages,
  newIdempotencyKey,
  putRating,
  searchArticles,
  sendMessage,
  updateConversation,
  type ArticleSummary,
  type Conversation,
  type KnowledgeArticle,
  type Message,
  type Resolution,
} from '../api/chat'
import { createRealtimeConnection } from '../api/realtime'

interface VisitorSession {
  conversationId: string
  visitorToken: string
}

const STORAGE_KEY = 'support-chat.visitor'
const DRAFT_KEY = 'support-chat.visitor.draft'

function loadSession(): VisitorSession | null {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY)
    if (!raw) {
      return null
    }

    const parsed = JSON.parse(raw) as Partial<VisitorSession>
    if (typeof parsed.conversationId === 'string' && typeof parsed.visitorToken === 'string') {
      return { conversationId: parsed.conversationId, visitorToken: parsed.visitorToken }
    }
  } catch (error) {
    console.warn('Не удалось прочитать сессию посетителя из sessionStorage.', error)
    return null
  }

  return null
}

function saveSession(session: VisitorSession) {
  sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session))
}

function clearSession() {
  sessionStorage.removeItem(STORAGE_KEY)
}

function loadDraft(): string {
  try {
    return sessionStorage.getItem(DRAFT_KEY) ?? ''
  } catch (error) {
    console.warn('Не удалось прочитать черновик сообщения из sessionStorage.', error)
    return ''
  }
}

function saveDraft(text: string) {
  try {
    if (text.length > 0) {
      sessionStorage.setItem(DRAFT_KEY, text)
    } else {
      sessionStorage.removeItem(DRAFT_KEY)
    }
  } catch (error) {
    console.warn('Не удалось сохранить черновик сообщения в sessionStorage.', error)
  }
}

function mergeMessages(current: Message[], incoming: Message[]): Message[] {
  const seen = new Set(current.map((message) => message.id))
  const merged = [...current]
  for (const message of incoming) {
    if (!seen.has(message.id)) {
      seen.add(message.id)
      merged.push(message)
    }
  }

  return merged.sort(
    (left, right) => new Date(left.createdAt).getTime() - new Date(right.createdAt).getTime(),
  )
}

function formatTime(value: string): string {
  return new Date(value).toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })
}

function statusLabel(conversation: Conversation | null): string {
  if (!conversation) {
    return 'Новый диалог'
  }

  if (conversation.status === 'waiting') {
    return 'Ожидает оператора'
  }

  if (conversation.status === 'active') {
    return 'Оператор на связи'
  }

  return 'Диалог закрыт'
}

function resolutionLabel(resolution: Resolution): string {
  if (resolution === 'operator') {
    return 'Вопрос решил оператор'
  }

  if (resolution === 'knowledge-base') {
    return 'Помогла статья базы знаний'
  }

  return 'Вопрос не решён'
}

export function VisitorChat() {
  const [session, setSession] = useState<VisitorSession | null>(() => loadSession())
  const [conversation, setConversation] = useState<Conversation | null>(null)
  const [messages, setMessages] = useState<Message[]>([])
  const [text, setText] = useState(() => loadDraft())
  const [error, setError] = useState<string | null>(null)
  const [sending, setSending] = useState(false)
  const [closing, setClosing] = useState(false)
  const [suggestions, setSuggestions] = useState<ArticleSummary[]>([])
  const [article, setArticle] = useState<KnowledgeArticle | null>(null)
  const [articleLoading, setArticleLoading] = useState(false)
  const [showClose, setShowClose] = useState(false)
  const [resolution, setResolution] = useState<Resolution>('unresolved')
  const [ratingScore, setRatingScore] = useState(0)
  const [ratingComment, setRatingComment] = useState('')
  const [ratingSaving, setRatingSaving] = useState(false)
  const [ratingError, setRatingError] = useState<string | null>(null)
  const [expired, setExpired] = useState(false)

  const afterRef = useRef<string | undefined>(undefined)
  const conversationRefreshRef = useRef<() => Promise<void>>(async () => {})
  const messagesRefreshRef = useRef<() => Promise<void>>(async () => {})
  const [openedArticle, setOpenedArticle] = useState(false)
  const messagesRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    messagesRef.current?.scrollTo({ top: messagesRef.current.scrollHeight, behavior: 'smooth' })
  }, [messages, suggestions, article])

  useEffect(() => {
    if (!session) {
      return
    }

    const activeSession = session
    let cancelled = false

    function handleFailure(caught: unknown) {
      if (cancelled) {
        return
      }

      if (caught instanceof ApiError && (caught.status === 401 || caught.status === 403)) {
        setExpired(true)
      } else {
        setError(errorMessage(caught))
      }
    }

    async function refreshConversation() {
      try {
        const current = await getConversation(
          activeSession.conversationId,
          activeSession.visitorToken,
        )
        if (cancelled) {
          return
        }

        setConversation(current)
        setError(null)
      } catch (caught) {
        handleFailure(caught)
      }
    }

    // Без after бэкенд отдаёт последние limit сообщений — это окно,
    // которое посетитель видит при первом открытии виджета.
    async function loadMessages(after?: string) {
      try {
        const page = await listMessages(
          activeSession.conversationId,
          activeSession.visitorToken,
          after,
        )
        if (cancelled) {
          return
        }

        if (page.items.length > 0) {
          afterRef.current = page.items[page.items.length - 1].id
        }

        setMessages((previous) => (after ? mergeMessages(previous, page.items) : page.items))
      } catch (caught) {
        handleFailure(caught)
      }
    }

    conversationRefreshRef.current = refreshConversation
    messagesRefreshRef.current = () => loadMessages(afterRef.current)

    const realtime = createRealtimeConnection(activeSession.visitorToken, {
      onMessageCreated: (event) => {
        if (cancelled || event.conversationId !== activeSession.conversationId) {
          return
        }

        afterRef.current = event.message.id
        setMessages((previous) => mergeMessages(previous, [event.message]))
        setConversation((previous) =>
          previous
            ? {
                ...previous,
                updatedAt: event.message.createdAt,
                lastMessage: {
                  text: event.message.text,
                  authorType: event.message.authorType,
                  createdAt: event.message.createdAt,
                },
              }
            : previous,
        )
      },
      onConversationChanged: (conversationId) => {
        if (!cancelled && conversationId === activeSession.conversationId) {
          void refreshConversation()
        }
      },
    })

    async function start() {
      try {
        await refreshConversation()
        await loadMessages()
        if (cancelled) {
          return
        }

        realtime.connection.onreconnected(() => {
          void refreshConversation()
          void loadMessages(afterRef.current)
        })
        await realtime.start()
      } catch (caught) {
        handleFailure(caught)
      }
    }

    void start()
    return () => {
      cancelled = true
      conversationRefreshRef.current = async () => {}
      messagesRefreshRef.current = async () => {}
      void realtime.stop()
    }
  }, [session])

  async function loadSuggestions(source: string, token: string) {
    const query = source.trim().slice(0, 500)
    if (query.length < 2) {
      setSuggestions([])
      return
    }

    try {
      const result = await searchArticles(query, token, 3)
      setSuggestions(result.items)
    } catch {
      // Подсказки не должны мешать переписке.
      setSuggestions([])
    }
  }

  async function handleSend(event: FormEvent) {
    event.preventDefault()
    const value = text.trim()
    if (value.length === 0) {
      setError('Введите сообщение.')
      return
    }

    if (value.length > 4000) {
      setError('Сообщение не должно превышать 4000 символов.')
      return
    }

    setSending(true)
    setError(null)
    try {
      if (!session) {
        const created = await createConversation(value, window.location.href, newIdempotencyKey())
        const createdSession = {
          conversationId: created.conversation.id,
          visitorToken: created.visitorToken,
        }
        saveSession(createdSession)
        afterRef.current = undefined
        setExpired(false)
        setConversation(created.conversation)
        setMessages([])
        setSession(createdSession)
        setText('')
        saveDraft('')
        void loadSuggestions(value, created.visitorToken)
      } else {
        const message = await sendMessage(
          session.conversationId,
          session.visitorToken,
          value,
          newIdempotencyKey(),
        )
        afterRef.current = message.id
        setMessages((previous) => mergeMessages(previous, [message]))
        setText('')
        saveDraft('')
        void loadSuggestions(value, session.visitorToken)
      }
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 409 && session) {
        await Promise.all([conversationRefreshRef.current(), messagesRefreshRef.current()])
      }

      setError(errorMessage(caught))
      if (caught instanceof ApiError && (caught.status === 401 || caught.status === 403)) {
        setExpired(true)
      }
    } finally {
      setSending(false)
    }
  }

  function startNewConversation() {
    clearSession()
    setSession(null)
    setConversation(null)
    setMessages([])
    setText('')
    saveDraft('')
    setError(null)
    setSuggestions([])
    setArticle(null)
    setShowClose(false)
    setRatingScore(0)
    setRatingComment('')
    setExpired(false)
    setOpenedArticle(false)
    afterRef.current = undefined
  }

  function openClosePanel() {
    const hasOperatorMessage = messages.some((message) => message.authorType === 'operator')
    const preferred: Resolution =
      openedArticle && !hasOperatorMessage
        ? 'knowledge-base'
        : hasOperatorMessage
          ? 'operator'
          : 'unresolved'
    setResolution(preferred)
    setShowClose(true)
  }

  async function submitClose(event: FormEvent) {
    event.preventDefault()
    if (!session) {
      return
    }

    setClosing(true)
    setError(null)
    try {
      const updated = await updateConversation(session.conversationId, session.visitorToken, {
        status: 'closed',
        resolution,
      })
      setConversation(updated)
      setShowClose(false)

      const page = await listMessages(session.conversationId, session.visitorToken, undefined, 100)
      setMessages((previous) => mergeMessages(previous, page.items))
      if (page.items.length > 0) {
        afterRef.current = page.items[page.items.length - 1].id
      }
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 409) {
        await Promise.all([conversationRefreshRef.current(), messagesRefreshRef.current()])
      }

      setError(errorMessage(caught))
    } finally {
      setClosing(false)
    }
  }

  async function openArticle(articleId: string) {
    if (!session) {
      return
    }

    setArticleLoading(true)
    setError(null)
    try {
      const found = await getArticle(articleId, session.visitorToken)
      setOpenedArticle(true)
      setArticle(found)
    } catch (caught) {
      setError(errorMessage(caught))
    } finally {
      setArticleLoading(false)
    }
  }

  async function submitRating(event: FormEvent) {
    event.preventDefault()
    if (!session || ratingScore < 1) {
      setRatingError('Поставьте оценку от 1 до 5.')
      return
    }

    setRatingSaving(true)
    setRatingError(null)
    try {
      const rating = await putRating(
        session.conversationId,
        session.visitorToken,
        ratingScore,
        ratingComment.trim() || undefined,
      )
      setConversation((previous) => (previous ? { ...previous, rating } : previous))
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 409) {
        await Promise.all([conversationRefreshRef.current(), messagesRefreshRef.current()])
      }

      setRatingError(errorMessage(caught))
    } finally {
      setRatingSaving(false)
    }
  }

  const hasOperatorMessage = messages.some((message) => message.authorType === 'operator')

  return (
    <section className="visitor-layout">
      <div className="visitor-card">
        <header className="chat-header">
          <div>
            <h1>Чат с поддержкой</h1>
            <p className="chat-hint">
              {conversation?.operator
                ? `Отвечает ${conversation.operator.displayName}`
                : 'Опишите проблему — мы подключим оператора.'}
            </p>
          </div>
          <span className={`status-badge status-${conversation?.status ?? 'new'}`}>
            {statusLabel(conversation)}
          </span>
        </header>

        {expired && (
          <div className="notice notice-warning">
            Сессия диалога недоступна. Начните новый диалог.
            <button type="button" className="inline-button" onClick={startNewConversation}>
              Новый диалог
            </button>
          </div>
        )}

        {conversation?.queue && (
          <div className="queue-box">
            <strong>Вы в очереди: {conversation.queue.position}</strong>
            <span>
              Примерное ожидание —{' '}
              {Math.max(1, Math.round(conversation.queue.estimatedWaitSeconds / 60))} мин.
            </span>
          </div>
        )}

        <div className="chat-messages" ref={messagesRef}>
          {messages.length === 0 && !conversation && (
            <div className="empty-state">
              <strong>Здравствуйте!</strong>
              <span>Напишите свой вопрос, и мы поможем разобраться.</span>
            </div>
          )}

          {messages.map((message) => (
            <article
              key={message.id}
              className={`message message-${message.authorType}`}
              aria-label={`Сообщение: ${message.authorName}`}
            >
              {message.authorType !== 'system' && (
                <div className="message-meta">
                  <span>{message.authorName}</span>
                  <time dateTime={message.createdAt}>{formatTime(message.createdAt)}</time>
                </div>
              )}
              <p>{message.text}</p>
              {message.authorType === 'system' && (
                <time className="message-time" dateTime={message.createdAt}>
                  {formatTime(message.createdAt)}
                </time>
              )}
            </article>
          ))}
        </div>

        {suggestions.length > 0 && (
          <aside className="suggestions">
            <h2>Возможно, поможет</h2>
            <div className="suggestion-list">
              {suggestions.map((suggestion) => (
                <button
                  key={suggestion.id}
                  type="button"
                  className="suggestion-card"
                  onClick={() => void openArticle(suggestion.id)}
                >
                  <strong>{suggestion.title}</strong>
                  <span>{suggestion.summary}</span>
                </button>
              ))}
            </div>
          </aside>
        )}

        {article && (
          <article className="article-view">
            <div className="article-view-header">
              <div>
                <h2>{article.title}</h2>
                <p>{article.summary}</p>
              </div>
              <button type="button" className="icon-button" onClick={() => setArticle(null)}>
                Закрыть
              </button>
            </div>
            <pre className="article-body">{article.body}</pre>
            <a href={article.url} target="_blank" rel="noreferrer">
              Открыть статью на сайте
            </a>
          </article>
        )}

        {articleLoading && <p className="chat-hint">Загружаю статью…</p>}

        {conversation?.status === 'closed' ? (
          conversation.rating ? (
            <div className="rating-summary">
              <strong>Спасибо за оценку!</strong>
              <div className="stars" aria-label={`Оценка ${conversation.rating.score} из 5`}>
                {[1, 2, 3, 4, 5].map((star) => (
                  <span
                    key={star}
                    className={star <= conversation.rating!.score ? 'star active' : 'star'}
                  >
                    ★
                  </span>
                ))}
              </div>
              {conversation.rating.comment && <p>{conversation.rating.comment}</p>}
            </div>
          ) : (
            <form className="rating-form" onSubmit={(event) => void submitRating(event)}>
              <strong>Оцените поддержку</strong>
              <div className="stars" role="group" aria-label="Оценка от 1 до 5">
                {[1, 2, 3, 4, 5].map((star) => (
                  <button
                    key={star}
                    type="button"
                    className={star <= ratingScore ? 'star-button active' : 'star-button'}
                    aria-label={`${star} из 5`}
                    onClick={() => setRatingScore(star)}
                  >
                    ★
                  </button>
                ))}
              </div>
              <textarea
                value={ratingComment}
                maxLength={500}
                rows={2}
                placeholder="Комментарий (необязательно)"
                onChange={(event) => setRatingComment(event.target.value)}
              />
              {ratingError && <p className="form-error">{ratingError}</p>}
              <button
                type="submit"
                className="primary-button"
                disabled={ratingSaving || ratingScore < 1}
              >
                {ratingSaving ? 'Сохраняю…' : 'Отправить оценку'}
              </button>
            </form>
          )
        ) : showClose ? (
          <form className="close-panel" onSubmit={(event) => void submitClose(event)}>
            <strong>Вопрос решён?</strong>
            <div className="resolution-list">
              <button
                type="button"
                className={resolution === 'operator' ? 'choice active' : 'choice'}
                disabled={!hasOperatorMessage}
                onClick={() => setResolution('operator')}
              >
                Да, помог оператор
              </button>
              <button
                type="button"
                className={resolution === 'knowledge-base' ? 'choice active' : 'choice'}
                disabled={!openedArticle}
                onClick={() => setResolution('knowledge-base')}
              >
                Да, помогла статья
              </button>
              <button
                type="button"
                className={resolution === 'unresolved' ? 'choice active' : 'choice'}
                onClick={() => setResolution('unresolved')}
              >
                Нет, вопрос не решён
              </button>
            </div>
            <p className="chat-hint">Выбранный итог: {resolutionLabel(resolution)}</p>
            <div className="button-row">
              <button type="submit" className="primary-button" disabled={closing}>
                {closing ? 'Закрываю…' : 'Завершить чат'}
              </button>
              <button
                type="button"
                className="secondary-button"
                onClick={() => setShowClose(false)}
              >
                Отмена
              </button>
            </div>
          </form>
        ) : (
          <>
            <form className="composer" onSubmit={(event) => void handleSend(event)}>
              <textarea
                value={text}
                rows={2}
                maxLength={4000}
                placeholder="Введите сообщение…"
                onChange={(event) => {
                  setText(event.target.value)
                  saveDraft(event.target.value)
                }}
                onKeyDown={(event) => {
                  if (event.key === 'Enter' && !event.shiftKey) {
                    event.preventDefault()
                    event.currentTarget.form?.requestSubmit()
                  }
                }}
              />
              <button type="submit" className="primary-button" disabled={sending}>
                {sending ? 'Отправляю…' : 'Отправить'}
              </button>
            </form>
            <div className="chat-footer">
              <button type="button" className="link-button" onClick={openClosePanel}>
                Завершить чат
              </button>
              {session && (
                <button type="button" className="link-button muted" onClick={startNewConversation}>
                  Начать заново
                </button>
              )}
            </div>
          </>
        )}

        {error && <div className="error-banner">{error}</div>}
      </div>
    </section>
  )
}
