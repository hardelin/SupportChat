export type ConversationStatus = 'waiting' | 'active' | 'closed'

export type Resolution = 'operator' | 'knowledge-base' | 'unresolved'

export type MessageAuthorType = 'visitor' | 'operator' | 'system'

export interface MessagePreview {
  text: string
  authorType: MessageAuthorType
  createdAt: string
}

export interface Message {
  id: string
  authorType: MessageAuthorType
  authorName: string
  text: string
  createdAt: string
}

export interface MessageList {
  items: Message[]
}

export interface Rating {
  score: number
  comment?: string
  createdAt: string
}

export interface OperatorRef {
  id: string
  displayName: string
}

export interface QueueInfo {
  position: number
  estimatedWaitSeconds: number
}

export interface Conversation {
  id: string
  status: ConversationStatus
  resolution?: Resolution
  createdAt: string
  updatedAt: string
  closedAt?: string
  operator?: OperatorRef
  lastMessage: MessagePreview
  queue?: QueueInfo
  rating?: Rating
}

export interface ConversationCreated {
  conversation: Conversation
  visitorToken: string
}

export interface ConversationPage {
  items: Conversation[]
  nextCursor?: string
}

export interface ArticleSummary {
  id: string
  slug: string
  title: string
  summary: string
  url: string
}

export interface ArticleList {
  items: ArticleSummary[]
}

export interface KnowledgeArticle extends ArticleSummary {
  body: string
  updatedAt: string
}

export interface OperatorSession {
  sessionId: string
  token: string
  expiresAt: string
  operator: OperatorRef
}

export interface FieldError {
  field: string
  issue: string
}

export interface ApiErrorBody {
  code: string
  message: string
  details?: FieldError[]
}

function fallbackErrorBody(status: number): ApiErrorBody {
  return {
    code: 'internal-error',
    message: `Запрос завершился с кодом ${status}.`,
  }
}

/** Ошибка API в едином формате из API.yaml. */
export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly details: FieldError[]
  readonly retryAfterSeconds: number | null

  constructor(status: number, body: ApiErrorBody, retryAfterSeconds: number | null) {
    super(body.message)
    this.name = 'ApiError'
    this.status = status
    this.code = body.code
    this.details = body.details ?? []
    this.retryAfterSeconds = retryAfterSeconds
  }
}

interface RequestOptions {
  method?: string
  body?: unknown
  token?: string
  idempotencyKey?: string
}

async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const headers = new Headers()
  if (options.body !== undefined) {
    headers.set('Content-Type', 'application/json')
  }

  if (options.token) {
    headers.set('Authorization', `Bearer ${options.token}`)
  }

  if (options.idempotencyKey) {
    headers.set('Idempotency-Key', options.idempotencyKey)
  }

  const response = await fetch(path, {
    method: options.method ?? 'GET',
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
  })

  if (!response.ok) {
    let body: ApiErrorBody
    try {
      const parsed = (await response.json()) as ApiErrorBody
      body =
        parsed && typeof parsed.message === 'string' ? parsed : fallbackErrorBody(response.status)
    } catch {
      body = fallbackErrorBody(response.status)
    }

    const retryAfter = Number(response.headers.get('Retry-After'))
    throw new ApiError(
      response.status,
      body,
      Number.isFinite(retryAfter) && retryAfter > 0 ? retryAfter : null,
    )
  }

  if (response.status === 204) {
    return undefined as T
  }

  return (await response.json()) as T
}

export function newIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID()
  }

  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (character) => {
    const random = Math.floor(Math.random() * 16)
    const value = character === 'x' ? random : (random & 0x3) | 0x8
    return value.toString(16)
  })
}

export function createConversation(
  text: string,
  sourceUrl?: string,
  idempotencyKey?: string,
): Promise<ConversationCreated> {
  return request<ConversationCreated>('/v1/conversations', {
    method: 'POST',
    token: undefined,
    idempotencyKey,
    body: { text, sourceUrl },
  })
}

export function getConversation(conversationId: string, token: string): Promise<Conversation> {
  return request<Conversation>(`/v1/conversations/${conversationId}`, { token })
}

export function updateConversation(
  conversationId: string,
  token: string,
  body: { status: 'active' } | { status: 'closed'; resolution: Resolution },
): Promise<Conversation> {
  return request<Conversation>(`/v1/conversations/${conversationId}`, {
    method: 'PATCH',
    token,
    body,
  })
}

export function listMessages(
  conversationId: string,
  token: string,
  after?: string,
  limit = 50,
): Promise<MessageList> {
  const query = new URLSearchParams()
  if (after) {
    query.set('after', after)
  }

  query.set('limit', String(limit))
  return request<MessageList>(`/v1/conversations/${conversationId}/messages?${query.toString()}`, {
    token,
  })
}

export function sendMessage(
  conversationId: string,
  token: string,
  text: string,
  idempotencyKey?: string,
): Promise<Message> {
  return request<Message>(`/v1/conversations/${conversationId}/messages`, {
    method: 'POST',
    token,
    idempotencyKey,
    body: { text },
  })
}

export function putRating(
  conversationId: string,
  token: string,
  score: number,
  comment?: string,
): Promise<Rating> {
  return request<Rating>(`/v1/conversations/${conversationId}/rating`, {
    method: 'PUT',
    token,
    body: { score, comment },
  })
}

export function searchArticles(query: string, token: string, limit = 3): Promise<ArticleList> {
  const params = new URLSearchParams({ query, limit: String(limit) })
  return request<ArticleList>(`/v1/knowledge-base/articles?${params.toString()}`, { token })
}

export function getArticle(articleId: string, token: string): Promise<KnowledgeArticle> {
  return request<KnowledgeArticle>(`/v1/knowledge-base/articles/${articleId}`, { token })
}

export interface OperatorRegistration {
  email: string
  password: string
  displayName: string
}

export interface OperatorRegistrationResult {
  status: string
  message: string
}

export function registerOperator(
  registration: OperatorRegistration,
): Promise<OperatorRegistrationResult> {
  return request<OperatorRegistrationResult>('/v1/operators', {
    method: 'POST',
    body: registration,
  })
}

export function login(email: string, password: string): Promise<OperatorSession> {
  return request<OperatorSession>('/v1/operator-sessions', {
    method: 'POST',
    body: { email, password },
  })
}

export function logout(sessionId: string, token: string): Promise<void> {
  return request<void>(`/v1/operator-sessions/${sessionId}`, {
    method: 'DELETE',
    token,
  })
}

export interface ConversationQuery {
  status?: ConversationStatus
  assignedToMe?: boolean
  cursor?: string
  limit?: number
}

export function listConversations(
  token: string,
  query: ConversationQuery = {},
): Promise<ConversationPage> {
  const params = new URLSearchParams()
  if (query.status) {
    params.set('status', query.status)
  }

  if (query.assignedToMe) {
    params.set('assigned-to-me', 'true')
  }

  if (query.cursor) {
    params.set('cursor', query.cursor)
  }

  if (query.limit) {
    params.set('limit', String(query.limit))
  }

  const suffix = params.size > 0 ? `?${params.toString()}` : ''
  return request<ConversationPage>(`/v1/conversations${suffix}`, { token })
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 429 && error.retryAfterSeconds) {
      return `${error.message} Повторите через ${error.retryAfterSeconds} с.`
    }

    return error.message
  }

  if (error instanceof Error) {
    return error.message
  }

  return 'Не удалось выполнить запрос. Проверьте соединение и попробуйте ещё раз.'
}
