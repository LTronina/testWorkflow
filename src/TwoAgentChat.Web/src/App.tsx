import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import './App.css'

type TranscriptTurn = {
  speaker: string
  message: string
}

type ChatWorkflowResponse = {
  seedMessage: string
  maxTurns: number
  transcript: TranscriptTurn[]
  finalReply: string
}

type ChatBubble = {
  id: string
  role: 'user' | 'assistant' | 'system'
  text: string
}

function App() {
  const [input, setInput] = useState('Help me understand recursion with a simple example.')
  const [maxTurns, setMaxTurns] = useState(3)
  const [isSending, setIsSending] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [result, setResult] = useState<ChatWorkflowResponse | null>(null)

  const bubbles = useMemo<ChatBubble[]>(() => {
    if (!result) {
      return []
    }

    const transcriptBubbles = result.transcript.map((turn, index): ChatBubble => {
      const role: ChatBubble['role'] = turn.speaker === 'teacher' ? 'assistant' : 'user'

      return {
        id: `${turn.speaker}-${index}`,
        role,
        text: turn.message,
      }
    })

    return [
      {
        id: 'seed',
        role: 'system',
        text: `Seed: ${result.seedMessage}`,
      },
      ...transcriptBubbles,
      {
        id: 'final',
        role: 'assistant',
        text: `Final reply: ${result.finalReply}`,
      },
    ]
  }, [result])

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    const trimmed = input.trim()
    if (!trimmed || isSending) {
      return
    }

    setError(null)
    setIsSending(true)

    try {
      const response = await fetch('/chat', {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({
          message: trimmed,
          maxTurns,
        }),
      })

      if (!response.ok) {
        const payload = (await response.json().catch(() => null)) as { error?: string } | null
        throw new Error(payload?.error ?? `Request failed with status ${response.status}`)
      }

      const payload = (await response.json()) as ChatWorkflowResponse
      setResult(payload)
    } catch (requestError) {
      const message = requestError instanceof Error ? requestError.message : 'Unknown request error.'
      setError(message)
    } finally {
      setIsSending(false)
    }
  }

  return (
    <main className="chat-shell">
      <header className="chat-header">
        <div>
          <p className="eyebrow">Two-Agent Workflow</p>
          <h1>Local Model Chat Console</h1>
        </div>
        <p className="status">Backend endpoint: <strong>/chat</strong></p>
      </header>

      <section className="chat-layout">
        <form className="composer" onSubmit={onSubmit}>
          <label htmlFor="message">Prompt</label>
          <textarea
            id="message"
            value={input}
            onChange={(event) => setInput(event.target.value)}
            rows={5}
            placeholder="Ask your two-agent workflow anything..."
            disabled={isSending}
          />

          <label htmlFor="turns">Max turns</label>
          <input
            id="turns"
            type="number"
            min={1}
            max={12}
            value={maxTurns}
            onChange={(event) => setMaxTurns(Number(event.target.value) || 1)}
            disabled={isSending}
          />

          <button type="submit" disabled={isSending || !input.trim()}>
            {isSending ? 'Running workflow...' : 'Send to workflow'}
          </button>

          {error ? <p className="error">{error}</p> : null}
        </form>

        <div className="timeline" aria-live="polite">
          {bubbles.length === 0 ? (
            <p className="empty">Send a prompt to see the teacher/student transcript here.</p>
          ) : (
            bubbles.map((bubble) => (
              <article key={bubble.id} className={`bubble bubble-${bubble.role}`}>
                <p>{bubble.text}</p>
              </article>
            ))
          )}
        </div>
      </section>
    </main>
  )
}

export default App
