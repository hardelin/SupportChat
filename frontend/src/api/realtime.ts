import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from '@microsoft/signalr'
import type { Message } from './chat'

export interface MessageCreatedEvent {
  conversationId: string
  message: Message
}

export interface RealtimeHandlers {
  onMessageCreated?: (_event: MessageCreatedEvent) => void
  onConversationChanged?: (_conversationId: string) => void
}

export interface RealtimeConnection {
  connection: HubConnection
  start: () => Promise<void>
  subscribeConversation: (_conversationId: string) => Promise<void>
  stop: () => Promise<void>
}

/**
 * Подключение к хабу обновлений. Посетитель авторизуется своим visitorToken,
 * оператор — JWT; сервер сам добавляет соединение в нужную группу.
 */
export function createRealtimeConnection(
  accessToken: string,
  handlers: RealtimeHandlers,
): RealtimeConnection {
  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/chat', { accessTokenFactory: () => accessToken })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build()

  connection.on('messageCreated', (event: MessageCreatedEvent) => {
    handlers.onMessageCreated?.(event)
  })
  connection.on('conversationChanged', (conversationId: string) => {
    handlers.onConversationChanged?.(conversationId)
  })

  let pendingConversation: string | null = null

  async function flushSubscription() {
    if (pendingConversation && connection.state === HubConnectionState.Connected) {
      await connection.invoke('SubscribeConversation', pendingConversation)
    }
  }

  // После переподключения сервер создаёт новое соединение и забывает группы.
  connection.onreconnected(() => {
    void flushSubscription()
  })

  async function start() {
    await connection.start()
    await flushSubscription()
  }

  async function subscribeConversation(conversationId: string) {
    pendingConversation = conversationId
    await flushSubscription()
  }

  return {
    connection,
    start,
    subscribeConversation,
    stop: () => connection.stop(),
  }
}
