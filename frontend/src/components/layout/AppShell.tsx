import { lazy, Suspense, useEffect } from 'react'
import { MotionConfig } from 'motion/react'
import { Outlet, useLocation } from 'react-router-dom'
import { useAuth } from '../../auth/AuthContext'
import { pageTitle } from '../../lib/pageTitle'
import { isWorkoutPath } from '../../lib/workoutPath'
import { useActiveWorkout } from '../ActiveWorkout/ActiveWorkoutContext'
import { ActiveWorkoutProvider } from '../ActiveWorkout/ActiveWorkoutProvider'
import { WorkoutBar } from '../ActiveWorkout/WorkoutBar'
import { clearChatEntries } from '../Chat/chatStorage'
import { ChatErrorBoundary } from '../Chat/ChatErrorBoundary'
import { SetSync } from '../Execution/SetSyncListeners'
import { ToastProvider } from '../ui/Toast'
import { AppNav } from './AppNav'
import { PageErrorBoundary } from './PageErrorBoundary'
import { PageLoading } from './PageLoading'
import { PageRegion } from './PageRegion'
import { ScrollToTop } from './ScrollToTop'
import './AppShell.css'

const ChatWidget = lazy(async () => ({ default: (await import('../Chat/ChatWidget')).ChatWidget }))

export function AppShell() {
  return (
    <ActiveWorkoutProvider>
      <ShellLayout />
    </ActiveWorkoutProvider>
  )
}

function ShellLayout() {
  const activeWorkout = useActiveWorkout()
  const { pathname } = useLocation()
  const { status, user } = useAuth()
  useEffect(() => {
    document.title = pageTitle(pathname)
  }, [pathname])
  useEffect(() => {
    if (status === 'anonymous') {
      clearChatEntries()
    }
  }, [status])

  const onWorkout = isWorkoutPath(pathname)
  const showNav = status === 'authenticated' && !onWorkout

  return (
    <MotionConfig reducedMotion="user">
      <ToastProvider>
        <ScrollToTop />
        <SetSync />
        <div
          className={`app-shell${pathname === '/register' ? ' app-shell--mirrored' : ''}${showNav ? ' app-shell--nav' : ''}${activeWorkout.status === 'active' ? ' app-shell--workout-bar' : ''}`}
        >
          <div className="app-shell__glow app-shell__glow--blue" aria-hidden="true" />
          <div className="app-shell__glow app-shell__glow--emerald" aria-hidden="true" />
          {showNav ? <AppNav /> : null}
          <PageRegion>
            <PageErrorBoundary resetKey={pathname}>
              <Suspense fallback={<PageLoading />}>
                <Outlet />
              </Suspense>
            </PageErrorBoundary>
          </PageRegion>
          {activeWorkout.status === 'active' ? (
            <WorkoutBar
              sessionId={activeWorkout.sessionId}
              name={activeWorkout.workout.name}
              startedAt={activeWorkout.startedAt}
            />
          ) : null}
          {status === 'authenticated' && user ? (
            <ChatErrorBoundary key={user.id}>
              <Suspense fallback={null}>
                <ChatWidget key={user.id} owner={user.id} hidden={onWorkout || pathname === '/settings'} />
              </Suspense>
            </ChatErrorBoundary>
          ) : null}
        </div>
      </ToastProvider>
    </MotionConfig>
  )
}
