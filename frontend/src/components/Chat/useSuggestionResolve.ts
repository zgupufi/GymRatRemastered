import { useEffect, useRef, useState } from 'react'
import type { ChatSuggestion, SuggestionAction } from './useChat'

export function useSuggestionResolve(
  { id, status }: ChatSuggestion,
  onResolve: (id: string, action: SuggestionAction) => Promise<void>,
  describeError: (error: unknown, action: SuggestionAction) => string,
) {
  const [busy, setBusy] = useState<SuggestionAction | null>(null)
  const [error, setError] = useState<string | null>(null)

  const cardRef = useRef<HTMLElement>(null)
  const acted = useRef(false)

  useEffect(() => {
    if (acted.current && status !== 'Pending') {
      acted.current = false
      if (document.activeElement === document.body) {
        cardRef.current?.focus()
      }
    }
  }, [status])

  const resolve = async (action: SuggestionAction) => {
    acted.current = true
    setBusy(action)
    setError(null)
    try {
      await onResolve(id, action)
    } catch (caught) {
      setError(describeError(caught, action))
    } finally {
      setBusy(null)
    }
  }

  return { busy, error, resolve, cardRef }
}
