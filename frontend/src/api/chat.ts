export type ConversationStatus = 'waiting' | 'active' | 'closed'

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

export interface Conversation {
  id: string
  status: ConversationStatus
  createdAt: string
  updatedAt: string
  lastMessage: MessagePreview
}

export interface ConversationCreated {
  conversation: Conversation
  visitorToken: string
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

/** Ошибка API в едином формате из API.yaml. */
export class ApiError extends Error {
  readonly status: number
  readonly code: string

  constructor(status: number, body: ApiErrorBody) {
    super(body.message)
    this.name = 'ApiError'
    this.status = status
    this.code = body.code
  }
}

async function request<T>(path: string, init: RequestInit): Promise<T> {
  const response = await fetch(path, init)

  if (!response.ok) {
    let body: ApiErrorBody = {
      code: 'internal-error',
      message: `Сервер вернул ошибку ${response.status}.`,
    }

    try {
      body = (await response.json()) as ApiErrorBody
    } catch {
      // Тело ответа не является JSON — оставляем сообщение по умолчанию.
    }

    throw new ApiError(response.status, body)
  }

  return (await response.json()) as T
}

function createIdempotencyKey(): string {
  return crypto.randomUUID()
}

/** Создаёт диалог вместе с первым сообщением посетителя. */
export function startConversation(text: string): Promise<ConversationCreated> {
  return request<ConversationCreated>('/v1/conversations', {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': createIdempotencyKey(),
    },
    body: JSON.stringify({ text, sourceUrl: window.location.href }),
  })
}

/** Отправляет сообщение в уже созданный диалог. */
export function sendMessage(
  conversationId: string,
  visitorToken: string,
  text: string,
): Promise<Message> {
  return request<Message>(`/v1/conversations/${conversationId}/messages`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Authorization: `Bearer ${visitorToken}`,
      'Idempotency-Key': createIdempotencyKey(),
    },
    body: JSON.stringify({ text }),
  })
}
