import { useCallback, useEffect, useRef, useState } from 'react'
import { prepareRestSignal, readSoundEnabled, signalRestOver, writeSoundEnabled } from '../lib/restSignal'
import { hideRestNowPlaying, showRestNowPlaying, updateRestNowPlaying } from '../lib/restNowPlaying'

const EXTEND_SECONDS = 30
const REDUCE_SECONDS = 10
const TICK_MS = 250
const FINISHED_VISIBLE_MS = 4000

function secondsLeft(endAt: number, now: number) {
  return Math.max(0, Math.ceil((endAt - now) / 1000))
}

export function useRestTimer() {
  const [endAt, setEndAt] = useState<number | null>(null)
  const [now, setNow] = useState(() => Date.now())
  const [finished, setFinished] = useState(false)
  const [soundEnabled, setSoundEnabled] = useState(readSoundEnabled)
  const endAtRef = useRef<number | null>(null)
  const soundRef = useRef(soundEnabled)
  const totalRef = useRef(0)
  const subtitleRef = useRef('')
  const skipRef = useRef<() => void>(() => undefined)
  const active = endAt !== null

  const nowPlaying = useCallback(
    (end: number) => ({
      endAt: end,
      totalSeconds: totalRef.current,
      subtitle: subtitleRef.current,
      onSkip: () => skipRef.current(),
    }),
    [],
  )

  const setEnd = useCallback((value: number | null) => {
    endAtRef.current = value
    setEndAt(value)
    setNow(Date.now())
  }, [])

  const finish = useCallback(
    (endedAt: number) => {
      setEnd(null)
      setFinished(true)
      signalRestOver(soundRef.current, endedAt)
      hideRestNowPlaying()
    },
    [setEnd],
  )

  const check = useCallback(() => {
    const end = endAtRef.current
    if (end === null) {
      return
    }
    const current = Date.now()
    if (current >= end) {
      finish(end)
    } else {
      setNow(current)
    }
  }, [finish])

  useEffect(() => {
    if (!active) {
      return
    }
    const id = window.setInterval(check, TICK_MS)
    document.addEventListener('visibilitychange', check)
    return () => {
      window.clearInterval(id)
      document.removeEventListener('visibilitychange', check)
    }
  }, [active, check])

  useEffect(() => hideRestNowPlaying, [])

  useEffect(() => {
    if (!finished) {
      return
    }
    const id = window.setTimeout(() => setFinished(false), FINISHED_VISIBLE_MS)
    return () => window.clearTimeout(id)
  }, [finished])

  const start = useCallback(
    (seconds: number, subtitle = '') => {
      setFinished(false)
      if (seconds > 0) {
        prepareRestSignal()
        const end = Date.now() + seconds * 1000
        totalRef.current = seconds
        subtitleRef.current = subtitle
        setEnd(end)
        showRestNowPlaying(nowPlaying(end))
      } else {
        hideRestNowPlaying()
        setEnd(null)
      }
    },
    [nowPlaying, setEnd],
  )

  const extend = useCallback(() => {
    if (endAtRef.current !== null) {
      const end = endAtRef.current + EXTEND_SECONDS * 1000
      totalRef.current += EXTEND_SECONDS
      setEnd(end)
      updateRestNowPlaying(nowPlaying(end))
    }
  }, [nowPlaying, setEnd])

  const reduce = useCallback(() => {
    if (endAtRef.current !== null) {
      const next = endAtRef.current - REDUCE_SECONDS * 1000
      if (next - Date.now() <= 0) {
        finish(Date.now())
      } else {
        totalRef.current = Math.max(1, totalRef.current - REDUCE_SECONDS)
        setEnd(next)
        updateRestNowPlaying(nowPlaying(next))
      }
    }
  }, [finish, nowPlaying, setEnd])

  const skip = useCallback(() => {
    hideRestNowPlaying()
    setFinished(false)
    setEnd(null)
  }, [setEnd])

  useEffect(() => {
    skipRef.current = skip
  }, [skip])

  const toggleSound = useCallback(() => {
    const next = !soundRef.current
    soundRef.current = next
    setSoundEnabled(next)
    writeSoundEnabled(next)
    if (next) {
      prepareRestSignal()
    }
  }, [])

  const remaining = endAt === null ? null : secondsLeft(endAt, now)

  return { remaining, finished, soundEnabled, start, extend, reduce, skip, toggleSound }
}
