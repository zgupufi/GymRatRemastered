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
import { NOT_FOUND_CODE, NOT_PENDING_CODE, OUTDATED_CODE, STALE_CODE } from './suggestionErrors'

export const HISTORY_LIMIT = 10

const UNUSABLE_REPLY_MESSAGE = 'The coach could not complete that request. Try again.'

function isUnusableReply(reply: string): boolean {
  return /<tool_call|<function=/i.test(reply)
}

const REQUEST_LIMIT_MS = 125_000

const TIMEOUT_MESSAGE = 'The coach took too long. Check your workouts before you try again.'

const PREPARED_TEXT = 'Here is what I prepared.'

const DONE_TEXT = 'Done.'

const MAX_HISTORY_TEXT = 8000

export type SuggestionAction = 'apply' | 'dismiss'

export type ChatSuggestion = CoachSuggestion & {
  editedSinceProposed?: boolean
  outdated?: boolean
  workoutDeleted?: boolean
}

const UNAVAILABLE_CODES = [STALE_CODE, NOT_PENDING_CODE, NOT_FOUND_CODE]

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
  const usable = entries.filter((entry) => entry.content.trim() !== '')
  const delivered = usable.filter((entry, index) => entry.kind !== 'error' && usable[index + 1]?.kind !== 'error')
  return withoutLeadingAssistant(withoutLeadingAssistant(delivered).slice(-HISTORY_LIMIT)).map((entry) => ({
    role: entry.kind === 'user' ? 'User' : 'Assistant',
    content: entry.content.slice(0, MAX_HISTORY_TEXT),
  }))
}

export function useChat(owner: string) {
  const [initial] = useState(() => loadChatEntries(owner))
  const [entries, setEntries] = useState<ChatEntry[]>(initial)
  const [pending, setPending] = useState(false)
  const nextId = useRef(nextIdAfter(initial))
  const entriesRef = useRef<ChatEntry[]>(initial)
  const lifetimeRef = useRef<AbortController | null>(null)
  const running = useRef(false)
  const [waiting, setWaiting] = useState<ChatEntry[]>([])
  const waitingRef = useRef<ChatEntry[]>([])

  useEffect(() => {
    const lifetime = new AbortController()
    lifetimeRef.current = lifetime
    return () => lifetime.abort()
  }, [])

  const isLive = useCallback(() => lifetimeRef.current !== null && !lifetimeRef.current.signal.aborted, [])

  const commit = useCallback(
    (update: (current: ChatEntry[]) => ChatEntry[]) => {
      if (!isLive()) {
        return
      }
      const next = update(entriesRef.current)
      entriesRef.current = next
      setEntries(next)
      if (next.length > 0) {
        saveChatEntries(owner, next)
      } else {
        clearChatEntries()
      }
    },
    [isLive, owner],
  )

  const updateAll = useCallback(
    (update: (current: ChatEntry[]) => ChatEntry[]) => {
      commit(update)
      if (isLive()) {
        waitingRef.current = update(waitingRef.current)
        setWaiting(waitingRef.current)
      }
    },
    [commit, isLive],
  )

  const refreshSuggestions = useCallback(
    async (signal?: AbortSignal, keepAnswered = true) => {
      const asked = pendingSuggestionIds(entriesRef.current)
      const pending = await getPendingSuggestions(signal)
      if (!isLive()) {
        return
      }
      const pendingIds = new Set(pending.items.map((suggestion) => suggestion.id))
      commit((current) =>
        withSuggestionStatus(current, (suggestion) =>
          suggestion.status === 'Pending' && asked.has(suggestion.id) && !pendingIds.has(suggestion.id)
            ? 'Expired'
            : suggestion.status,
        ),
      )
      const inChat = new Set(entriesRef.current.flatMap((entry) => entry.suggestions ?? []).map((item) => item.id))
      const answered = keepAnswered
        ? waitingRef.current
            .flatMap((entry) => entry.suggestions ?? [])
            .filter((item) => item.status !== 'Pending' && !inChat.has(item.id))
        : []
      const fresh = pending.items.filter(
        (item) => !inChat.has(item.id) && !answered.some((kept) => kept.id === item.id),
      )
      const suggestions = [...fresh, ...answered]
      waitingRef.current = suggestions.length > 0 ? [{ id: -1, kind: 'assistant', content: '', suggestions }] : []
      setWaiting(waitingRef.current)
    },
    [commit, isLive],
  )

  const send = useCallback(
    async (text: string) => {
      const lifetime = lifetimeRef.current
      if (!lifetime || lifetime.signal.aborted || running.current) {
        return
      }
      running.current = true
      const history = toHistory(entriesRef.current)
      commit((current) => [...current, { id: nextId.current++, kind: 'user', content: text }])
      setPending(true)
      const request = new AbortController()
      let timedOut = false
      const timer = setTimeout(() => {
        timedOut = true
        request.abort()
      }, REQUEST_LIMIT_MS)
      const cancel = () => request.abort()
      lifetime.signal.addEventListener('abort', cancel)
      const fail = (content: string) =>
        commit((current) => [...current, { id: nextId.current++, kind: 'error', content, retryText: text }])
      try {
        const result = await sendChatMessage(text, history, request.signal)
        if (lifetime.signal.aborted) {
          return
        }
        const hasCards = (result.suggestions?.length ?? 0) > 0
        if (isUnusableReply(result.reply) || (result.reply.trim() === '' && !hasCards && !result.workoutsChanged)) {
          fail(UNUSABLE_REPLY_MESSAGE)
          return
        }
        const content = result.reply.trim() === '' ? (hasCards ? PREPARED_TEXT : DONE_TEXT) : result.reply
        commit((current) => [
          ...current,
          {
            id: nextId.current++,
            kind: 'assistant',
            content,
            workoutsChanged: result.workoutsChanged,
            ...(hasCards ? { suggestions: result.suggestions } : {}),
          },
        ])
        if (result.workoutsChanged) {
          announceWorkoutsChanged()
        }
        if (hasCards) {
          refreshSuggestions().catch(() => undefined)
        }
      } catch (error) {
        if (!lifetime.signal.aborted) {
          fail(timedOut ? TIMEOUT_MESSAGE : errorMessage(error))
          refreshSuggestions().catch(() => undefined)
        }
      } finally {
        clearTimeout(timer)
        lifetime.signal.removeEventListener('abort', cancel)
        running.current = false
        if (!lifetime.signal.aborted) {
          setPending(false)
        }
      }
    },
    [commit, refreshSuggestions],
  )

  const retry = useCallback(
    (errorId: number) => {
      const current = entriesRef.current
      const index = current.findIndex((entry) => entry.id === errorId)
      const failed = current[index]
      if (!failed?.retryText || running.current) {
        return
      }
      const dropped = new Set([errorId])
      if (current[index - 1]?.kind === 'user') {
        dropped.add(current[index - 1].id)
      }
      commit((entriesNow) => entriesNow.filter((entry) => !dropped.has(entry.id)))
      return send(failed.retryText)
    },
    [commit, send],
  )

  const clear = useCallback(() => {
    commit(() => [])
    refreshSuggestions().catch(() => undefined)
  }, [commit, refreshSuggestions])

  const resolveSuggestion = useCallback(
    async (suggestionId: string, action: SuggestionAction) => {
      const target = findSuggestion([...entriesRef.current, ...waitingRef.current], suggestionId)
      try {
        if (action === 'apply') {
          await applySuggestion(suggestionId)
        } else {
          await dismissSuggestion(suggestionId)
        }
      } catch (error) {
        if (!isLive()) {
          return
        }
        const code = error instanceof ApiError ? error.code : undefined
        if (code === OUTDATED_CODE) {
          updateAll((current) => withUnavailable(current, suggestionId, { outdated: true }))
          return
        }
        if (!target || !code || !UNAVAILABLE_CODES.includes(code)) {
          throw error
        }
        if (action === 'apply' && code === NOT_FOUND_CODE && target.kind === 'DeleteWorkout') {
          updateAll((current) => withWorkoutDeleted(current, target.workoutId))
          announceWorkoutsChanged()
          return
        }
        updateAll((current) => withUnavailable(current, suggestionId, { editedSinceProposed: code === STALE_CODE }))
        if (action === 'apply' && code !== STALE_CODE) {
          announceWorkoutsChanged()
          refreshSuggestions().catch(() => undefined)
        }
        return
      }
      if (!isLive()) {
        return
      }
      const status: SuggestionStatus = action === 'apply' ? 'Applied' : 'Dismissed'
      updateAll((current) =>
        withSuggestionStatus(current, (suggestion) => (suggestion.id === suggestionId ? status : suggestion.status)),
      )
      if (action === 'apply') {
        announceWorkoutsChanged()
        if (target?.kind === 'DeleteWorkout') {
          updateAll((current) => withWorkoutDeleted(current, target.workoutId))
        }
      }
    },
    [updateAll, isLive, refreshSuggestions],
  )

  return { entries, waiting, pending, send, retry, clear, resolveSuggestion, refreshSuggestions }
}
