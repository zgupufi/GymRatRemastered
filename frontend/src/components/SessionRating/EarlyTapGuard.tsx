import { useLayoutEffect, useRef, type MouseEvent, type ReactNode } from 'react'

const ARRIVAL_TAP_GUARD_MS = 500

export function EarlyTapGuard({ children }: { children: ReactNode }) {
  const arrivedAt = useRef(0)

  useLayoutEffect(() => {
    arrivedAt.current = performance.now()
  }, [])

  const ignoreEarlyTap = (event: MouseEvent) => {
    if (event.detail > 0 && performance.now() - arrivedAt.current < ARRIVAL_TAP_GUARD_MS) {
      event.preventDefault()
      event.stopPropagation()
    }
  }

  return <div onClickCapture={ignoreEarlyTap}>{children}</div>
}
