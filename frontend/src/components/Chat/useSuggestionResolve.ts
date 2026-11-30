import { useState } from 'react'
import type { SuggestionAction } from './useChat'

export function useSuggestionResolve(
  id: string,
  onResolve: (id: string, action: SuggestionAction) => Promise<void>,
  describeError: (error: unknown, action: SuggestionAction) => string,
) {
  const [busy, setBusy] = useState<SuggestionAction | null>(null)
  const [error, setError] = useState<string | null>(null)

  const resolve = async (action: SuggestionAction) => {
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

  return { busy, error, resolve }
}
