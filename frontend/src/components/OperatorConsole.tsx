import { useEffect, useRef, useState, type FormEvent } from 'react'
import {
  ApiError,
  errorMessage,
  getConversation,
  listConversations,
  listMessages,
  login,
  logout,
  newIdempotencyKey,
  registerOperator,
  sendMessage,
  updateConversation,
  type Conversation,
  type ConversationStatus,
  type Message,
  type OperatorRef,
  type Resolution,
} from '../api/chat'
import { createRealtimeConnection } from '../api/realtime'

interface OperatorSessionState {
  sessionId: string
  token: string
  expiresAt: string
  operator: OperatorRef
}

type StatusFilter = ConversationStatus | 'all'
type OperatorResolution = Exclude<Resolution, 'knowledge-base'>

const STORAGE_KEY = 'support-chat.operator'
const SELECTED_KEY = 'support-chat.operator.conversation'
const DRAFT_PREFIX = 'support-chat.operator.draft.'

function loadSession(): OperatorSessionState | null {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY)
    if (!raw) {
      return null
    }

    const parsed = JSON.parse(raw) as Partial<OperatorSessionState>
    if (
      typeof parsed.sessionId === 'string' &&
      typeof parsed.token === 'string' &&
      typeof parsed.expiresAt === 'string' &&
      parsed.operator &&
      typeof parsed.operator.id === 'string' &&
      typeof parsed.operator.displayName === 'string'
    ) {
      if (new Date(parsed.expiresAt).getTime() <= Date.now()) {
        sessionStorage.removeItem(STORAGE_KEY)
        return null
      }

      return {
        sessionId: parsed.sessionId,
        token: parsed.token,
        expiresAt: parsed.expiresAt,
        operator: parsed.operator,
      }
    }
  } catch (error) {
    console.warn('Не удалось прочитать сессию оператора из sessionStorage.', error)
    return null
  }

  return null
}

function saveSession(session: OperatorSessionState) {
  sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session))
}

function clearSession() {
  sessionStorage.removeItem(STORAGE_KEY)
}

function loadSelectedId(): string | null {
  try {
    const raw = sessionStorage.getItem(SELECTED_KEY)
    return raw && raw.length > 0 ? raw : null
  } catch (error) {
    console.warn('Не удалось прочитать открытый диалог оператора из sessionStorage.', error)
    return null
  }
}

function saveSelectedId(conversationId: string | null) {
  try {
    if (conversationId) {
      sessionStorage.setItem(SELECTED_KEY, conversationId)
    } else {
      sessionStorage.removeItem(SELECTED_KEY)
    }
  } catch (error) {
    console.warn('Не удалось сохранить открытый диалог оператора в sessionStorage.', error)
  }
}

function loadDraft(conversationId: string | null): string {
  if (!conversationId) {
    return ''
  }

  try {
    return sessionStorage.getItem(DRAFT_PREFIX + conversationId) ?? ''
  } catch (error) {
    console.warn('Не удалось прочитать черновик сообщения из sessionStorage.', error)
    return ''
  }
}

function saveDraft(conversationId: string | null, text: string) {
  if (!conversationId) {
    return
  }

  try {
    if (text.length > 0) {
      sessionStorage.setItem(DRAFT_PREFIX + conversationId, text)
    } else {
      sessionStorage.removeItem(DRAFT_PREFIX + conversationId)
    }
  } catch (error) {
    console.warn('Не удалось сохранить черновик сообщения в sessionStorage.', error)
  }
}

function clearDrafts() {
  try {
    const keys: string[] = []
    for (let index = 0; index < sessionStorage.length; index += 1) {
      const key = sessionStorage.key(index)
      if (key?.startsWith(DRAFT_PREFIX)) {
        keys.push(key)
      }
    }

    for (const key of keys) {
      sessionStorage.removeItem(key)
    }
  } catch (error) {
    console.warn('Не удалось очистить черновики сообщений в sessionStorage.', error)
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

function mergeConversations(fresh: Conversation[], current: Conversation[]): Conversation[] {
  const seen = new Set(fresh.map((conversation) => conversation.id))
  return [...fresh, ...current.filter((conversation) => !seen.has(conversation.id))]
}

function formatTime(value: string): string {
  return new Date(value).toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })
}

function formatDateTime(value: string): string {
  return new Date(value).toLocaleString('ru-RU', {
    day: '2-digit',
    month: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  })
}

function statusLabel(status: ConversationStatus): string {
  if (status === 'waiting') {
    return 'В очереди'
  }

  if (status === 'active') {
    return 'В работе'
  }

  return 'Закрыт'
}

function resolutionLabel(resolution: Resolution): string {
  if (resolution === 'operator') {
    return 'Решил оператор'
  }

  if (resolution === 'knowledge-base') {
    return 'Помогла статья'
  }

  return 'Не решён'
}

function authorLabel(message: Message): string {
  if (message.authorType === 'operator') {
    return message.authorName
  }

  if (message.authorType === 'visitor') {
    return 'Посетитель'
  }

  return 'Система'
}

function isAuthError(error: unknown): boolean {
  return error instanceof ApiError && (error.status === 401 || error.status === 403)
}

export function OperatorConsole() {
  const [session, setSession] = useState<OperatorSessionState | null>(() => loadSession())
  const [mode, setMode] = useState<'login' | 'register'>('login')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [displayName, setDisplayName] = useState('')
  const [loggingIn, setLoggingIn] = useState(false)
  const [registering, setRegistering] = useState(false)
  const [loginError, setLoginError] = useState<string | null>(null)
  const [registrationNotice, setRegistrationNotice] = useState<string | null>(null)

  const [statusFilter, setStatusFilter] = useState<StatusFilter>('all')
  const [assignedToMe, setAssignedToMe] = useState(false)
  const [conversations, setConversations] = useState<Conversation[]>([])
  const [nextCursor, setNextCursor] = useState<string | null>(null)
  const [listError, setListError] = useState<string | null>(null)
  const [loadingMore, setLoadingMore] = useState(false)

  const [selectedId, setSelectedId] = useState<string | null>(() => loadSelectedId())
  const [selected, setSelected] = useState<Conversation | null>(null)
  const [messages, setMessages] = useState<Message[]>([])
  const [detailError, setDetailError] = useState<string | null>(null)
  const [text, setText] = useState(() => loadDraft(selectedId))
  const [sending, setSending] = useState(false)
  const [taking, setTaking] = useState(false)
  const [closing, setClosing] = useState(false)
  const [showClose, setShowClose] = useState(false)

  const messagesRef = useRef<HTMLDivElement>(null)
  const selectedIdRef = useRef<string | null>(null)
  const listRefreshRef = useRef<() => Promise<void>>(async () => {})
  const detailRefreshRef = useRef<() => Promise<void>>(async () => {})
  const subscribeConversationRef = useRef<(_conversationId: string) => void>(() => {})

  useEffect(() => {
    messagesRef.current?.scrollTo({ top: messagesRef.current.scrollHeight, behavior: 'smooth' })
  }, [messages])

  useEffect(() => {
    selectedIdRef.current = selectedId
    saveSelectedId(selectedId)
  }, [selectedId])

  // Начальная загрузка списка и его обновление по событиям без периодического
  // опроса. При смене фильтров список перечитывается с первой страницы.
  useEffect(() => {
    if (!session) {
      return
    }

    const activeSession = session
    let cancelled = false
    let firstLoad = true
    let inFlight = false
    let pending = false

    async function loadList() {
      if (inFlight) {
        pending = true
        return
      }

      inFlight = true
      try {
        const page = await listConversations(activeSession.token, {
          status: statusFilter === 'all' ? undefined : statusFilter,
          assignedToMe,
          limit: 20,
        })
        if (cancelled) {
          return
        }

        setConversations((current) =>
          firstLoad ? page.items : mergeConversations(page.items, current),
        )
        setNextCursor(page.nextCursor ?? null)
        setListError(null)
        firstLoad = false
      } catch (caught) {
        if (cancelled) {
          return
        }

        if (isAuthError(caught)) {
          clearSession()
          setSession(null)
          setLoginError('Сессия оператора истекла. Войдите снова.')
        } else {
          setListError(errorMessage(caught))
        }
      } finally {
        inFlight = false
        if (pending && !cancelled) {
          pending = false
          void loadList()
        }
      }
    }

    listRefreshRef.current = loadList
    void loadList()

    return () => {
      cancelled = true
      listRefreshRef.current = async () => {}
    }
  }, [session, statusFilter, assignedToMe])

  // Загрузка выбранного диалога и подписка на его сообщения. Обновления
  // приходят событиями: messageCreated дополняет переписку, conversationChanged
  // перечитывает карточку диалога.
  useEffect(() => {
    if (!session || !selectedId) {
      return
    }

    const activeSession = session
    const conversationId = selectedId
    let cancelled = false
    let initialized = false
    let after: string | undefined
    let inFlight = false
    let pending = false

    async function loadDetail() {
      if (inFlight) {
        pending = true
        return
      }

      inFlight = true
      try {
        const details = await getConversation(conversationId, activeSession.token)
        if (cancelled) {
          return
        }

        setSelected(details)

        const page = await listMessages(
          conversationId,
          activeSession.token,
          initialized ? after : undefined,
          100,
        )
        if (cancelled) {
          return
        }

        initialized = true
        if (page.items.length > 0) {
          after = page.items[page.items.length - 1].id
        }

        setMessages((current) =>
          current.length === 0 ? page.items : mergeMessages(current, page.items),
        )
        setDetailError(null)
      } catch (caught) {
        if (cancelled) {
          return
        }

        if (isAuthError(caught)) {
          clearSession()
          setSession(null)
          setLoginError('Сессия оператора истекла. Войдите снова.')
        } else if (caught instanceof ApiError && caught.status === 404) {
          saveDraft(conversationId, '')
          setSelectedId(null)
          setSelected(null)
          setMessages([])
          setDetailError('Диалог больше недоступен.')
        } else {
          setDetailError(errorMessage(caught))
        }
      } finally {
        inFlight = false
        if (pending && !cancelled) {
          pending = false
          void loadDetail()
        }
      }
    }

    detailRefreshRef.current = loadDetail
    void loadDetail()
    subscribeConversationRef.current(conversationId)

    return () => {
      cancelled = true
      detailRefreshRef.current = async () => {}
    }
  }, [session, selectedId])

  // Одно соединение SignalR на сессию оператора. Сообщения в выбранном диалоге
  // добавляются сразу, а список перечитывается с небольшой задержкой, чтобы
  // пачка событий не порождала лишние запросы.
  useEffect(() => {
    if (!session) {
      return
    }

    const activeSession = session
    let cancelled = false
    let listTimer: number | undefined

    function scheduleListRefresh() {
      if (listTimer !== undefined) {
        window.clearTimeout(listTimer)
      }

      listTimer = window.setTimeout(() => {
        listTimer = undefined
        void listRefreshRef.current()
      }, 300)
    }

    const realtime = createRealtimeConnection(activeSession.token, {
      onMessageCreated: (event) => {
        if (cancelled || event.conversationId !== selectedIdRef.current) {
          return
        }

        setMessages((current) => mergeMessages(current, [event.message]))
      },
      onConversationChanged: (conversationId) => {
        if (cancelled) {
          return
        }

        if (conversationId === selectedIdRef.current) {
          void detailRefreshRef.current()
        }

        scheduleListRefresh()
      },
    })

    subscribeConversationRef.current = (conversationId: string) => {
      void realtime.subscribeConversation(conversationId)
    }

    async function start() {
      try {
        await realtime.start()
        if (cancelled) {
          return
        }

        realtime.connection.onreconnected(() => {
          void listRefreshRef.current()
          if (selectedIdRef.current) {
            void detailRefreshRef.current()
          }
        })
      } catch (caught) {
        if (!cancelled) {
          setListError(errorMessage(caught))
        }
      }
    }

    void start()

    return () => {
      cancelled = true
      if (listTimer !== undefined) {
        window.clearTimeout(listTimer)
      }

      subscribeConversationRef.current = () => {}
      void realtime.stop()
    }
  }, [session])

  async function handleLogin(event: FormEvent) {
    event.preventDefault()
    setLoggingIn(true)
    setLoginError(null)
    try {
      const result = await login(email.trim(), password)
      const next: OperatorSessionState = {
        sessionId: result.sessionId,
        token: result.token,
        expiresAt: result.expiresAt,
        operator: result.operator,
      }
      saveSession(next)
      setSession(next)
      setConversations([])
      setNextCursor(null)
      setSelectedId(null)
      setSelected(null)
      setMessages([])
      setText('')
      setStatusFilter('all')
      setAssignedToMe(false)
      clearDrafts()
    } catch (caught) {
      setLoginError(errorMessage(caught))
    } finally {
      setLoggingIn(false)
    }
  }

  async function handleRegister(event: FormEvent) {
    event.preventDefault()
    setRegistering(true)
    setLoginError(null)
    setRegistrationNotice(null)
    try {
      const result = await registerOperator({
        email: email.trim(),
        password,
        displayName: displayName.trim(),
      })
      setRegistrationNotice(result.message)
      setMode('login')
      setPassword('')
      setDisplayName('')
    } catch (caught) {
      setLoginError(errorMessage(caught))
    } finally {
      setRegistering(false)
    }
  }

  async function handleLogout() {
    if (!session) {
      return
    }

    try {
      await logout(session.sessionId, session.token)
    } catch (caught) {
      setLoginError(
        `Не удалось закрыть сессию на сервере. ${errorMessage(caught)} Локальные данные очищены.`,
      )
    }

    clearSession()
    clearDrafts()
    setSession(null)
    setConversations([])
    setNextCursor(null)
    setSelectedId(null)
    setSelected(null)
    setMessages([])
    setText('')
    setShowClose(false)
    setDetailError(null)
  }

  function selectConversation(conversationId: string) {
    setSelectedId(conversationId)
    setSelected(null)
    setMessages([])
    setDetailError(null)
    setText(loadDraft(conversationId))
    setShowClose(false)
  }

  async function loadMore() {
    if (!session || !nextCursor) {
      return
    }

    setLoadingMore(true)
    try {
      const page = await listConversations(session.token, {
        status: statusFilter === 'all' ? undefined : statusFilter,
        assignedToMe,
        cursor: nextCursor,
        limit: 20,
      })
      setConversations((current) => mergeConversations(current, page.items))
      setNextCursor(page.nextCursor ?? null)
    } catch (caught) {
      setListError(errorMessage(caught))
    } finally {
      setLoadingMore(false)
    }
  }

  async function takeConversation() {
    if (!session || !selected) {
      return
    }

    setTaking(true)
    setDetailError(null)
    try {
      const updated = await updateConversation(selected.id, session.token, { status: 'active' })
      setSelected(updated)
      setConversations((current) =>
        current.map((conversation) => (conversation.id === updated.id ? updated : conversation)),
      )
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 409) {
        await Promise.all([listRefreshRef.current(), detailRefreshRef.current()])
      }

      setDetailError(errorMessage(caught))
    } finally {
      setTaking(false)
    }
  }

  async function closeConversation(resolution: OperatorResolution) {
    if (!session || !selected) {
      return
    }

    setClosing(true)
    setDetailError(null)
    try {
      const updated = await updateConversation(selected.id, session.token, {
        status: 'closed',
        resolution,
      })
      setSelected(updated)
      setShowClose(false)
      setConversations((current) =>
        current.map((conversation) => (conversation.id === updated.id ? updated : conversation)),
      )

      const page = await listMessages(selected.id, session.token, undefined, 100)
      setMessages((current) => mergeMessages(current, page.items))
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 409) {
        await Promise.all([listRefreshRef.current(), detailRefreshRef.current()])
      }

      setDetailError(errorMessage(caught))
    } finally {
      setClosing(false)
    }
  }

  async function handleSend(event: FormEvent) {
    event.preventDefault()
    if (!session || !selected) {
      return
    }

    const value = text.trim()
    if (value.length === 0) {
      setDetailError('Введите сообщение.')
      return
    }

    if (value.length > 4000) {
      setDetailError('Сообщение не должно превышать 4000 символов.')
      return
    }

    setSending(true)
    setDetailError(null)
    try {
      const message = await sendMessage(selected.id, session.token, value, newIdempotencyKey())
      setMessages((current) => mergeMessages(current, [message]))
      setText('')
      saveDraft(selected.id, '')
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 409) {
        await Promise.all([listRefreshRef.current(), detailRefreshRef.current()])
      }

      setDetailError(errorMessage(caught))
    } finally {
      setSending(false)
    }
  }

  if (!session) {
    const isRegister = mode === 'register'
    return (
      <section className="login-screen">
        <form
          className="login-card"
          onSubmit={(event) => {
            if (isRegister) {
              void handleRegister(event)
            } else {
              void handleLogin(event)
            }
          }}
        >
          <h1>Консоль оператора</h1>
          <p className="chat-hint">
            {isRegister
              ? 'Создайте учётную запись, чтобы отвечать на обращения посетителей.'
              : 'Войдите, чтобы отвечать на обращения посетителей.'}
          </p>

          {isRegister && (
            <label className="field">
              <span>Имя</span>
              <input
                type="text"
                value={displayName}
                autoComplete="name"
                required
                maxLength={100}
                onChange={(event) => setDisplayName(event.target.value)}
              />
            </label>
          )}

          <label className="field">
            <span>Электронная почта</span>
            <input
              type="email"
              value={email}
              autoComplete="username"
              required
              onChange={(event) => setEmail(event.target.value)}
            />
          </label>

          <label className="field">
            <span>Пароль</span>
            <input
              type="password"
              value={password}
              autoComplete={isRegister ? 'new-password' : 'current-password'}
              required
              minLength={8}
              maxLength={128}
              onChange={(event) => setPassword(event.target.value)}
            />
          </label>

          {loginError && <p className="form-error">{loginError}</p>}
          {registrationNotice && <p className="demo-hint">{registrationNotice}</p>}

          <button type="submit" className="primary-button" disabled={loggingIn || registering}>
            {isRegister
              ? registering
                ? 'Регистрирую…'
                : 'Зарегистрироваться'
              : loggingIn
                ? 'Вхожу…'
                : 'Войти'}
          </button>

          <button
            type="button"
            className="link-button muted"
            onClick={() => {
              setMode(isRegister ? 'login' : 'register')
              setLoginError(null)
              setRegistrationNotice(null)
            }}
          >
            {isRegister ? 'У меня уже есть аккаунт' : 'Создать аккаунт'}
          </button>
        </form>
      </section>
    )
  }

  const waitingCount = conversations.filter(
    (conversation) => conversation.status === 'waiting',
  ).length
  const canReply = selected?.status === 'active'
  const canTake = selected?.status === 'waiting'
  const canClose = selected !== null && selected.status !== 'closed'

  return (
    <section className="operator-layout">
      <aside className="operator-sidebar">
        <header className="operator-header">
          <div>
            <strong>{session.operator.displayName}</strong>
            <span className="chat-hint">Консоль оператора</span>
          </div>
          <button type="button" className="secondary-button" onClick={() => void handleLogout()}>
            Выйти
          </button>
        </header>

        <div className="operator-toolbar">
          <label className="field compact">
            <span>Статус</span>
            <select
              value={statusFilter}
              onChange={(event) => setStatusFilter(event.target.value as StatusFilter)}
            >
              <option value="all">Все диалоги</option>
              <option value="waiting">В очереди</option>
              <option value="active">В работе</option>
              <option value="closed">Закрытые</option>
            </select>
          </label>

          <label className="checkbox">
            <input
              type="checkbox"
              checked={assignedToMe}
              onChange={(event) => setAssignedToMe(event.target.checked)}
            />
            <span>Только мои</span>
          </label>

          <span className="queue-counter">В очереди: {waitingCount}</span>
        </div>

        {listError && <div className="error-banner">{listError}</div>}

        <div className="conversation-list">
          {conversations.length === 0 && <p className="empty-state">Диалогов пока нет.</p>}

          {conversations.map((conversation) => (
            <button
              key={conversation.id}
              type="button"
              className={
                conversation.id === selectedId ? 'conversation-item active' : 'conversation-item'
              }
              onClick={() => selectConversation(conversation.id)}
            >
              <div className="conversation-top">
                <span className={`status-badge status-${conversation.status}`}>
                  {statusLabel(conversation.status)}
                </span>
                <time dateTime={conversation.updatedAt}>
                  {formatDateTime(conversation.updatedAt)}
                </time>
              </div>
              <p className="conversation-preview">{conversation.lastMessage.text}</p>
              <div className="conversation-meta">
                <span>
                  {conversation.lastMessage.authorType === 'visitor'
                    ? 'Посетитель'
                    : (conversation.operator?.displayName ?? 'Поддержка')}
                </span>
                {conversation.rating && (
                  <span className="rating-inline">★ {conversation.rating.score}/5</span>
                )}
              </div>
            </button>
          ))}

          {nextCursor && (
            <button
              type="button"
              className="secondary-button load-more"
              disabled={loadingMore}
              onClick={() => void loadMore()}
            >
              {loadingMore ? 'Загружаю…' : 'Показать ещё'}
            </button>
          )}
        </div>
      </aside>

      <main className="operator-main">
        {!selected ? (
          <div className="detail-placeholder">
            <strong>Выберите диалог</strong>
            <span>Слева показаны обращения посетителей. Начните с очереди.</span>
          </div>
        ) : (
          <>
            <header className="detail-header">
              <div>
                <div className="detail-title">
                  <span className={`status-badge status-${selected.status}`}>
                    {statusLabel(selected.status)}
                  </span>
                  <h2>Диалог {selected.id.slice(0, 8)}</h2>
                </div>
                <p className="chat-hint">
                  Создан {formatDateTime(selected.createdAt)}
                  {selected.operator && ` · Оператор: ${selected.operator.displayName}`}
                  {selected.resolution && ` · Итог: ${resolutionLabel(selected.resolution)}`}
                </p>
              </div>

              <div className="detail-actions">
                {canTake && (
                  <button
                    type="button"
                    className="primary-button"
                    disabled={taking}
                    onClick={() => void takeConversation()}
                  >
                    {taking ? 'Беру…' : 'Взять в работу'}
                  </button>
                )}
                {canClose && (
                  <button
                    type="button"
                    className="secondary-button"
                    onClick={() => setShowClose((current) => !current)}
                  >
                    {showClose ? 'Отмена' : 'Закрыть диалог'}
                  </button>
                )}
              </div>
            </header>

            {selected.rating && (
              <div className="rating-summary compact">
                <strong>Оценка посетителя</strong>
                <span className="stars-inline" aria-label={`Оценка ${selected.rating.score} из 5`}>
                  {'★'.repeat(selected.rating.score)}
                  {'☆'.repeat(5 - selected.rating.score)}
                </span>
                {selected.rating.comment && <p>{selected.rating.comment}</p>}
              </div>
            )}

            {showClose && (
              <div className="close-panel">
                <strong>Каким итогом закрыть диалог?</strong>
                <div className="button-row">
                  <button
                    type="button"
                    className="primary-button"
                    disabled={closing}
                    onClick={() => void closeConversation('operator')}
                  >
                    {closing ? 'Закрываю…' : 'Вопрос решён'}
                  </button>
                  <button
                    type="button"
                    className="secondary-button"
                    disabled={closing}
                    onClick={() => void closeConversation('unresolved')}
                  >
                    Не решён
                  </button>
                </div>
              </div>
            )}

            <div className="chat-messages" ref={messagesRef}>
              {messages.map((message) => (
                <article
                  key={message.id}
                  className={`message message-${message.authorType}`}
                  aria-label={`Сообщение: ${authorLabel(message)}`}
                >
                  <div className="message-meta">
                    <span>{authorLabel(message)}</span>
                    <time dateTime={message.createdAt}>{formatTime(message.createdAt)}</time>
                  </div>
                  <p>{message.text}</p>
                </article>
              ))}
            </div>

            {canReply ? (
              <form className="composer" onSubmit={(event) => void handleSend(event)}>
                <textarea
                  value={text}
                  rows={2}
                  maxLength={4000}
                  placeholder="Ответ посетителю…"
                  onChange={(event) => {
                    setText(event.target.value)
                    saveDraft(selectedId, event.target.value)
                  }}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter' && !event.shiftKey) {
                      event.preventDefault()
                      event.currentTarget.form?.requestSubmit()
                    }
                  }}
                />
                <button type="submit" className="primary-button" disabled={sending}>
                  {sending ? 'Отправляю…' : 'Ответить'}
                </button>
              </form>
            ) : (
              <p className="detail-note">
                {selected.status === 'waiting'
                  ? 'Возьмите диалог в работу, чтобы ответить посетителю.'
                  : 'Диалог закрыт. Переписка доступна только для чтения.'}
              </p>
            )}

            {detailError && <div className="error-banner">{detailError}</div>}
          </>
        )}
      </main>
    </section>
  )
}
