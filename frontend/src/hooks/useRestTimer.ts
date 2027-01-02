import { useMemo, useSyncExternalStore } from 'react'
import {
  extendRest,
  getRestSnapshot,
  reduceRest,
  skipRest,
  startRest,
  subscribeRest,
  toggleRestSound,
} from '../lib/restTimer'

export function useRestTimer(sessionId: string | null = null, userId: string | null = null) {
  const snapshot = useSyncExternalStore(subscribeRest, getRestSnapshot)
  const mine =
    (snapshot.sessionId === null || sessionId === null || snapshot.sessionId === sessionId) &&
    (snapshot.userId === null || userId === null || snapshot.userId === userId)
  const actions = useMemo(
    () => ({
      start: (seconds: number, subtitle = '') => startRest(seconds, subtitle, sessionId, userId),
      extend: extendRest,
      reduce: reduceRest,
      skip: skipRest,
      toggleSound: toggleRestSound,
    }),
    [sessionId, userId],
  )
  return {
    remaining: mine ? snapshot.remaining : null,
    finished: mine && snapshot.finishedAt !== null,
    finishedAt: mine ? snapshot.finishedAt : null,
    soundEnabled: snapshot.soundEnabled,
    ...actions,
  }
}
