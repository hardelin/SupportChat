import { useEffect, useRef, useState, type FormEvent } from 'react'
import './App.css'
import { ApiError, sendMessage, startConversation } from './api/chat'

interface Session {
  conversationId: string
  visitorToken: string
}

interface SentMessage {
  key: string
  text: string
  createdAt: string
}

function formatTime(value: string): string {
  return new Date(value).toLocaleTimeString('ru-RU', {
    hour: '2-digit',
    minute: '2-digit',
  })
}

function App() {
  const [text, setText] = useState('')
  const [messages, setMessages] = useState<SentMessage[]>([])
  const [session, setSession] = useState<Session | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [sending, setSending] = useState(false)
  const messagesRef = useRef<HTMLUListElement>(null)

  useEffect(() => {
    messagesRef.current?.scrollTo({
      top: messagesRef.current.scrollHeight,
      behavior: 'smooth',
    })
  }, [messages])

  async function sendCurrentMessage() {
    const body = text.trim()

    if (body === '') {
      setError('Введите сообщение.')
      return
    }

    if (sending) {
      return
    }

    setError(null)
    setSending(true)

    try {
      if (session === null) {
        const created = await startConversation(body)
        setSession({
          conversationId: created.conversation.id,
          visitorToken: created.visitorToken,
        })
        setMessages((current) => [
          ...current,
          {
            key: created.conversation.id,
            text: body,
            createdAt: created.conversation.createdAt,
          },
        ])
      } else {
        const sent = await sendMessage(session.conversationId, session.visitorToken, body)
        setMessages((current) => [
          ...current,
          { key: sent.id, text: sent.text, createdAt: sent.createdAt },
        ])
      }

      setText('')
    } catch (caught) {
      setError(
        caught instanceof ApiError
          ? caught.message
          : 'Не удалось отправить сообщение. Проверьте соединение и попробуйте ещё раз.',
      )
    } finally {
      setSending(false)
    }
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    void sendCurrentMessage()
  }

  return (
    <main className="chat">
      <header className="chat-header">
        <h1>Чат поддержки</h1>
        <p className="chat-hint">Демо-версия: сообщения не сохраняются.</p>
      </header>
      <ul ref={messagesRef} className="chat-messages" aria-live="polite">
        {messages.length === 0 && (
          <li className="chat-empty">Напишите сообщение — оно появится здесь.</li>
        )}
        {messages.map((message) => (
          <li key={message.key}>
            {message.text}
            <time className="chat-message-time" dateTime={message.createdAt}>
              {formatTime(message.createdAt)}
            </time>
          </li>
        ))}
      </ul>
      {error !== null && (
        <p className="chat-error" role="alert">
          {error}
        </p>
      )}
      <form onSubmit={handleSubmit}>
        <input
          value={text}
          onChange={(event) => setText(event.target.value)}
          placeholder="Введите сообщение…"
          aria-label="Текст сообщения"
          maxLength={4000}
        />
        <button type="submit" disabled={sending}>
          {sending ? 'Отправка…' : 'Отправить'}
        </button>
      </form>
    </main>
  )
}

export default App
