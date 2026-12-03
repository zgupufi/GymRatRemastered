import { useCallback, useEffect, useRef, useState } from 'react'
import { ApiError } from '../../api/client'
import { sendChatMessage, type ChatHistoryItem } from '../../api/chat'
import {
  applySuggestion,
  dismissSuggestion,
  getPendingSuggestions,
  type CoachSuggestion,
  type SuggestionStatus,
} from '../../api/coach'
import { friendlyErrorMessage } from '../../api/errors'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'
import { clearChatEntries, loadChatEntries, saveChatEntries } from './chatStorage'
import { isWorkoutProposal } from './suggestionKind'

export const HISTORY_LIMIT = 10

const UNUSABLE_REPLY_MESSAGE = 'The coach could not complete that request. Try again.'

function isUnusableReply(reply: string): boolean {
  return /<tool_call|<function=/i.test(reply)
}

const CHANGED_EVENT = 'gymrat:chat-changed'

export type SuggestionAction = 'apply' | 'dismiss'

export type ChatSuggestion = CoachSuggestion & {
  editedSinceProposed?: boolean
  outdated?: boolean
  workoutDeleted?: boolean
}

const STALE_CODE = 'BLException_CoachService_SuggestionStale'

const OUTDATED_CODE = 'BLException_CoachService_SuggestionOutdated'

const UNAVAILABLE_CODES = [
  STALE_CODE,
  'BLException_CoachService_SuggestionNotPending',
  'BLException_CoachService_SuggestionNotFound',
]

export interface ChatEntry {
  id: number
  kind: 'user' | 'assistant' | 'error'
  content: string
  workoutsChanged?: boolean
  retryText?: string
  suggestions?: ChatSuggestion[]
}

function withSuggestionStatus(
  entries: ChatEntry[],
  statusFor: (suggestion: CoachSuggestion) => SuggestionStatus,
): ChatEntry[] {
  return entries.map((entry) =>
    entry.suggestions
      ? {
          ...entry,
          suggestions: entry.suggestions.map((suggestion) => ({ ...suggestion, status: statusFor(suggestion) })),
        }
      : entry,
  )
}

function findSuggestion(entries: ChatEntry[], id: string): ChatSuggestion | undefined {
  return entries.flatMap((entry) => entry.suggestions ?? []).find((suggestion) => suggestion.id === id)
}

function withUnavailable(
  entries: ChatEntry[],
  id: string,
  why: Pick<ChatSuggestion, 'editedSinceProposed' | 'outdated'>,
): ChatEntry[] {
  return entries.map((entry) =>
    entry.suggestions
      ? {
          ...entry,
          suggestions: entry.suggestions.map((suggestion) =>
            suggestion.id === id ? { ...suggestion, status: 'Expired' as const, ...why } : suggestion,
          ),
        }
      : entry,
  )
}

function withWorkoutDeleted(entries: ChatEntry[], workoutId: string): ChatEntry[] {
  return entries.map((entry) =>
    entry.suggestions
      ? {
          ...entry,
          suggestions: entry.suggestions.map((suggestion) =>
            suggestion.workoutId === workoutId && suggestion.status === 'Pending'
              ? { ...suggestion, status: 'Expired' as const, workoutDeleted: true }
              : suggestion,
          ),
        }
      : entry,
  )
}

function pendingSuggestionIds(entries: ChatEntry[]): Set<string> {
  return new Set(
    entries
      .flatMap((entry) => entry.suggestions ?? [])
      .filter((suggestion) => suggestion.status === 'Pending')
      .map((suggestion) => suggestion.id),
  )
}

function nextIdAfter(entries: ChatEntry[]): number {
  return entries.reduce((highest, entry) => Math.max(highest, entry.id + 1), 0)
}

function errorMessage(error: unknown): string {
  if (error instanceof ApiError && error.code && error.status >= 400 && error.status < 500) {
    return error.message
  }
  return friendlyErrorMessage(error)
}

function withoutLeadingAssistant(entries: ChatEntry[]): ChatEntry[] {
  const firstUser = entries.findIndex((entry) => entry.kind === 'user')
  return firstUser === -1 ? [] : entries.slice(firstUser)
}

export function toHistory(entries: ChatEntry[]): ChatHistoryItem[] {
  const delivered = entries.filter((entry, index) => entry.kind !== 'error' && entries[index + 1]?.kind !== 'error')
  return withoutLeadingAssistant(withoutLeadingAssistant(delivered).slice(-HISTORY_LIMIT)).map((entry) => ({
    role: entry.kind === 'user' ? 'User' : 'Assistant',
    content: entry.content,
  }))
}

export function useChat() {
  const [initial] = useState(loadChatEntries)
  const [entries, setEntries] = useState<ChatEntry[]>(initial)
  const [pending, setPending] = useState(false)
  const nextId = useRef(nextIdAfter(initial))
  const entriesRef = useRef<ChatEntry[]>(initial)

  const instance = useRef(Symbol('chat'))

  const commit = useCallback((next: ChatEntry[]) => {
    entriesRef.current = next
    setEntries(next)
    if (next.length > 0) {
      saveChatEntries(next)
    } else {
      clearChatEntries()
    }
    window.dispatchEvent(new CustomEvent<symbol>(CHANGED_EVENT, { detail: instance.current }))
  }, [])

  useEffect(() => {
    const onChanged = (event: Event) => {
      if ((event as CustomEvent<symbol>).detail === instance.current) {
        return
      }
      const stored = loadChatEntries()
      entriesRef.current = stored
      nextId.current = Math.max(nextId.current, nextIdAfter(stored))
      setEntries(stored)
    }
    window.addEventListener(CHANGED_EVENT, onChanged)
    return () => window.removeEventListener(CHANGED_EVENT, onChanged)
  }, [])

  const send = useCallback(
    async (text: string) => {
      const history = toHistory(entriesRef.current)
      commit([...entriesRef.current, { id: nextId.current++, kind: 'user', content: text }])
      setPending(true)
      try {
        const result = await sendChatMessage(text, history)
        if (isUnusableReply(result.reply)) {
          commit([
            ...entriesRef.current,
            { id: nextId.current++, kind: 'error', content: UNUSABLE_REPLY_MESSAGE, retryText: text },
          ])
          return
        }
        commit([
          ...entriesRef.current,
          {
            id: nextId.current++,
            kind: 'assistant',
            content: result.reply,
            workoutsChanged: result.workoutsChanged,
            ...(result.suggestions?.length ? { suggestions: result.suggestions } : {}),
          },
        ])
        if (result.workoutsChanged) {
          announceWorkoutsChanged()
        }
      } catch (error) {
        commit([
          ...entriesRef.current,
          { id: nextId.current++, kind: 'error', content: errorMessage(error), retryText: text },
        ])
      } finally {
        setPending(false)
      }
    },
    [commit],
  )

  const retry = useCallback(
    (errorId: number) => {
      const current = entriesRef.current
      const index = current.findIndex((entry) => entry.id === errorId)
      const failed = current[index]
      if (!failed?.retryText) {
        return
      }
      commit(current.slice(0, index - 1))
      return send(failed.retryText)
    },
    [commit, send],
  )

  const clear = useCallback(() => commit([]), [commit])

  const refreshSuggestions = useCallback(
    async (signal?: AbortSignal) => {
      const asked = pendingSuggestionIds(entriesRef.current)
      if (asked.size === 0) {
        return
      }
      const pending = await getPendingSuggestions(signal)
      const pendingIds = new Set(pending.items.map((suggestion) => suggestion.id))
      commit(
        withSuggestionStatus(entriesRef.current, (suggestion) =>
          suggestion.status === 'Pending' && asked.has(suggestion.id) && !pendingIds.has(suggestion.id)
            ? 'Expired'
            : suggestion.status,
        ),
      )
    },
    [commit],
  )

  const resolveSuggestion = useCallback(
    async (suggestionId: string, action: SuggestionAction) => {
      const target = findSuggestion(entriesRef.current, suggestionId)
      try {
        if (action === 'apply') {
          await applySuggestion(suggestionId)
        } else {
          await dismissSuggestion(suggestionId)
        }
      } catch (error) {
        const code = error instanceof ApiError ? error.code : undefined
        if (code === OUTDATED_CODE) {
          commit(withUnavailable(entriesRef.current, suggestionId, { outdated: true }))
          return
        }
        if (!target || !isWorkoutProposal(target) || !code || !UNAVAILABLE_CODES.includes(code)) {
          throw error
        }
        commit(withUnavailable(entriesRef.current, suggestionId, { editedSinceProposed: code === STALE_CODE }))
        if (action === 'apply' && code !== STALE_CODE) {
          announceWorkoutsChanged()
          refreshSuggestions().catch(() => undefined)
        }
        return
      }
      const status: SuggestionStatus = action === 'apply' ? 'Applied' : 'Dismissed'
      commit(
        withSuggestionStatus(entriesRef.current, (suggestion) =>
          suggestion.id === suggestionId ? status : suggestion.status,
        ),
      )
      if (action === 'apply') {
        announceWorkoutsChanged()
        if (target?.kind === 'DeleteWorkout') {
          commit(withWorkoutDeleted(entriesRef.current, target.workoutId))
        }
      }
    },
    [commit, refreshSuggestions],
  )

  return { entries, pending, send, retry, clear, resolveSuggestion, refreshSuggestions }
}
