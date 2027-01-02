import { act, cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { Link, MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { getActiveSession, getPendingRating, type ActiveSession } from '../../api/sessions'
import { noPendingRating } from '../../test/pendingRating'
import { getWorkout, type Workout } from '../../api/workouts'
import { AuthContext, type AuthApi, type AuthStatus } from '../../auth/AuthContext'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'
import { getRestSnapshot, skipRest, startRest } from '../../lib/restTimer'
import { expectNoA11yViolations } from '../../test/a11y'
import { enqueueSave } from '../Execution/saveQueue'
import { AppShell } from '../layout/AppShell'

vi.mock('../../api/sessions')
vi.mock('../../api/workouts')
vi.mock('../Chat/ChatWidget', () => ({ ChatWidget: () => null }))

const workout = { id: 'w1', name: 'Push day', exercises: [{ order: 1 }] } as unknown as Workout

const none: ActiveSession = { sessionId: null, workoutId: null, startedAt: null, readiness: null, exercises: [] }

function open(secondsAgo = 761): ActiveSession {
  return {
    sessionId: 's1',
    workoutId: 'w1',
    startedAt: new Date(Date.now() - secondsAgo * 1000).toISOString(),
    readiness: null,
    exercises: [],
  }
}

function renderShell(path = '/progress', status: AuthStatus = 'authenticated') {
  window.scrollTo = vi.fn()
  return render(
    <MemoryRouter initialEntries={[path]}>
      <AuthContext.Provider value={{ status } as AuthApi}>
        <Routes>
          <Route element={<AppShell />}>
            <Route path="progress" element={<Link to="/split">Go to split</Link>} />
            <Route path="split" element={<p>Split page</p>} />
            <Route path="workout/:sessionId" element={<Link to="/progress">Leave</Link>} />
            <Route path="*" element={<p>Other page</p>} />
          </Route>
        </Routes>
      </AuthContext.Provider>
    </MemoryRouter>,
  )
}

function bar() {
  return screen.queryByRole('complementary', { name: 'Workout in progress' })
}

describe('workout in progress bar', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  beforeEach(() => {
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    vi.mocked(getActiveSession).mockResolvedValue(open())
    vi.mocked(getWorkout).mockResolvedValue(workout)
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it.each(['/progress', '/split', '/settings', '/exercises/e1', '/nowhere'])(
    'shows the open workout on %s with a link back to it',
    async (path) => {
      const { container } = renderShell(path)

      const link = await screen.findByRole('link', { name: /Push day/ })

      expect(link).toHaveAttribute('href', '/workout/s1')
      expect(link).toHaveTextContent(/Workout in progress · 12:4\d/)
      expect(link).toHaveTextContent('Resume')
      expect(container.querySelector('.app-shell--workout-bar')).not.toBeNull()
    },
  )

  it('has no accessibility violations', async () => {
    renderShell()
    await screen.findByRole('link', { name: /Push day/ })

    await expectNoA11yViolations()
  })

  it('returns to the workout when tapped and hides itself there', async () => {
    renderShell()

    await userEvent.click(await screen.findByRole('link', { name: /Push day/ }))

    expect(screen.getByRole('link', { name: 'Leave' })).toBeInTheDocument()
    expect(bar()).not.toBeInTheDocument()
  })

  it('does not ask for the session on the workout screen', async () => {
    renderShell('/workout/s1')
    await act(() => new Promise((resolve) => setTimeout(resolve, 10)))

    expect(getActiveSession).not.toHaveBeenCalled()
    expect(bar()).not.toBeInTheDocument()
  })

  it.each<AuthStatus>(['anonymous', 'loading'])('stays hidden while %s', async (status) => {
    renderShell('/progress', status)
    await act(() => new Promise((resolve) => setTimeout(resolve, 10)))

    expect(getActiveSession).not.toHaveBeenCalled()
    expect(bar()).not.toBeInTheDocument()
  })

  it.each<[string, ActiveSession]>([
    ['there is no open session', none],
    ['the session has no start time', { ...open(), startedAt: null }],
  ])('stays hidden when %s', async (_, session) => {
    vi.mocked(getActiveSession).mockResolvedValue(session)
    renderShell()
    await waitFor(() => expect(getActiveSession).toHaveBeenCalled())
    await act(() => new Promise((resolve) => setTimeout(resolve, 10)))

    expect(bar()).not.toBeInTheDocument()
  })

  it('stays hidden when the workout has no exercises left', async () => {
    vi.mocked(getWorkout).mockResolvedValue({ ...workout, exercises: [] })
    renderShell()
    await waitFor(() => expect(getWorkout).toHaveBeenCalled())
    await act(() => new Promise((resolve) => setTimeout(resolve, 10)))

    expect(bar()).not.toBeInTheDocument()
  })

  it('stays hidden when the session cannot be loaded', async () => {
    vi.mocked(getActiveSession).mockRejectedValue(new Error('network'))
    renderShell()
    await waitFor(() => expect(getActiveSession).toHaveBeenCalled())
    await act(() => new Promise((resolve) => setTimeout(resolve, 10)))

    expect(bar()).not.toBeInTheDocument()
  })

  it('keeps showing the workout when a refresh fails', async () => {
    renderShell()
    await screen.findByRole('link', { name: /Push day/ })
    vi.mocked(getActiveSession).mockRejectedValue(new Error('network'))

    await userEvent.click(screen.getByRole('link', { name: 'Go to split' }))
    await waitFor(() => expect(getActiveSession).toHaveBeenCalledTimes(2))

    expect(bar()).toBeInTheDocument()
  })

  it('shows the running rest, then rest over, and nothing after skip', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    renderShell()
    await screen.findByRole('link', { name: /Push day/ })
    act(() => startRest(5, 'Bench press', 's1'))
    await waitFor(() => expect(bar()).toHaveTextContent('Rest 00:05'))

    act(() => {
      vi.advanceTimersByTime(5_500)
    })
    expect(bar()).toHaveTextContent('Rest over')

    act(() => skipRest())
    expect(bar()).not.toHaveTextContent('Rest')
    vi.useRealTimers()
  })

  it('keeps a rest when the session cannot be loaded and ends it when no workout is open', async () => {
    startRest(60, 'Bench press', 's1')
    vi.mocked(getActiveSession).mockRejectedValue(new Error('network'))
    renderShell()
    await waitFor(() => expect(getActiveSession).toHaveBeenCalled())
    await act(() => new Promise((resolve) => setTimeout(resolve, 10)))
    expect(getRestSnapshot().remaining).not.toBeNull()

    cleanup()
    vi.mocked(getActiveSession).mockResolvedValue(none)
    renderShell()
    await waitFor(() => expect(getRestSnapshot().remaining).toBeNull())
  })

  it('ends the rest of another workout and on logout', async () => {
    startRest(60, 'Bench press', 'other-session', null)
    renderShell()
    await screen.findByRole('link', { name: /Push day/ })
    expect(getRestSnapshot().remaining).toBeNull()

    cleanup()
    startRest(60, 'Bench press', 's1')
    renderShell('/progress', 'anonymous')
    await waitFor(() => expect(getRestSnapshot().remaining).toBeNull())
  })

  it('disappears after the workout is finished', async () => {
    renderShell()
    await userEvent.click(await screen.findByRole('link', { name: /Push day/ }))
    vi.mocked(getActiveSession).mockResolvedValue(none)

    await userEvent.click(screen.getByRole('link', { name: 'Leave' }))

    expect(bar()).not.toBeInTheDocument()
    await waitFor(() => expect(getActiveSession).toHaveBeenCalledTimes(2))
    expect(bar()).not.toBeInTheDocument()
  })

  it('checks again when the app becomes visible', async () => {
    renderShell()
    await screen.findByRole('link', { name: /Push day/ })
    vi.mocked(getActiveSession).mockResolvedValue(none)

    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })

    await waitFor(() => expect(bar()).not.toBeInTheDocument())
  })

  it('picks up a renamed workout', async () => {
    renderShell()
    await screen.findByRole('link', { name: /Push day/ })
    vi.mocked(getWorkout).mockResolvedValue({ ...workout, name: 'Chest day' })

    act(() => announceWorkoutsChanged())

    expect(await screen.findByRole('link', { name: /Chest day/ })).toBeInTheDocument()
  })

  it('waits for pending set saves before reading the session', async () => {
    let completeSave!: () => void
    const saved = enqueueSave(
      () =>
        new Promise<void>((resolve) => {
          completeSave = resolve
        }),
    )
    renderShell()
    await act(() => new Promise((resolve) => setTimeout(resolve, 10)))
    expect(getActiveSession).not.toHaveBeenCalled()

    await act(async () => {
      completeSave()
      await saved
    })

    expect(await screen.findByRole('link', { name: /Push day/ })).toBeInTheDocument()
  })
})
