import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router-dom'
import { pageTitle } from '../../lib/pageTitle'
import { isWorkoutPath } from '../../lib/workoutPath'

export function PageRegion({ children }: { children: ReactNode }) {
  const { pathname } = useLocation()
  const region = useRef<HTMLDivElement>(null)
  const shownPath = useRef(pathname)
  const userActed = useRef(false)
  const [announcement, setAnnouncement] = useState('')

  useEffect(() => {
    const act = () => {
      userActed.current = true
    }
    window.addEventListener('pointerdown', act, { capture: true, once: true })
    window.addEventListener('keydown', act, { capture: true, once: true })
    return () => {
      window.removeEventListener('pointerdown', act, { capture: true })
      window.removeEventListener('keydown', act, { capture: true })
    }
  }, [])

  useEffect(() => {
    const previous = shownPath.current
    shownPath.current = pathname
    if (!userActed.current || previous === pathname || (isWorkoutPath(previous) && isWorkoutPath(pathname))) {
      return
    }
    setAnnouncement(pageTitle(pathname))
    if (!region.current?.contains(document.activeElement)) {
      region.current?.focus({ preventScroll: true })
    }
  }, [pathname])

  return (
    <>
      <p className="visually-hidden" role="status">
        {announcement}
      </p>
      <div ref={region} className="app-shell__page" tabIndex={-1}>
        {children}
      </div>
    </>
  )
}
