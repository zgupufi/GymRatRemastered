import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router-dom'
import { pageTitle } from '../../lib/pageTitle'
import { isWorkoutPath } from '../../lib/workoutPath'

export function PageRegion({ children }: { children: ReactNode }) {
  const { pathname } = useLocation()
  const region = useRef<HTMLDivElement>(null)
  const shownPath = useRef(pathname)
  const [announcement, setAnnouncement] = useState('')

  useEffect(() => {
    const previous = shownPath.current
    shownPath.current = pathname
    if (previous === pathname || (isWorkoutPath(previous) && isWorkoutPath(pathname))) {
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
