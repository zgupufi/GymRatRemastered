import { useEffect, useRef } from 'react'

const EVENT_NAME = 'gymrat:workouts-changed'

export type WorkoutsChangeSource = 'coach' | 'page'

export function announceWorkoutsChanged(source: WorkoutsChangeSource = 'coach'): void {
  window.dispatchEvent(new CustomEvent<WorkoutsChangeSource>(EVENT_NAME, { detail: source }))
}

export function useWorkoutsChanged(onChanged: (source: WorkoutsChangeSource) => void): void {
  const callbackRef = useRef(onChanged)

  useEffect(() => {
    callbackRef.current = onChanged
  })

  useEffect(() => {
    const listener = (event: Event) => {
      const source = event instanceof CustomEvent && event.detail === 'page' ? 'page' : 'coach'
      callbackRef.current(source)
    }
    window.addEventListener(EVENT_NAME, listener)
    return () => window.removeEventListener(EVENT_NAME, listener)
  }, [])
}
