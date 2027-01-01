import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { getExercise, searchExercises } from './api/exercises'
import { apiClient, setAccessToken } from './api/client'
import { login, WeightUnit } from './api/auth'
import { getUserProfile } from './api/users'
import { AuthProvider } from './auth/AuthProvider'
import { givenRestorableSession } from './test/sessionFixture'
import { getActiveSession, getPendingRating } from './api/sessions'
import { noPendingRating } from './test/pendingRating'
import { deleteSession, getSessionDetail, getSessionHistory, saveCorrectedSets } from './api/sessionHistory'
import { getSplit } from './api/split'
import { getWorkoutSummaries } from './api/workouts'
import { AppRoutes } from './routes'

vi.mock('./api/sessions')
vi.mock('./api/sessionHistory')
vi.mock('./api/split')
vi.mock('./api/exercises')
vi.mock('./api/workouts')
vi.mock('./api/users')
vi.mock('./api/auth', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./api/auth')>()),
  login: vi.fn(),
}))

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <AuthProvider>
        <AppRoutes />
      </AuthProvider>
    </MemoryRouter>,
  )
}

function rejectAfterRestoring() {
  let restored = false
  return vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
    if ((input as string) === '/api/auth/refresh' && !restored) {
      restored = true
      return Promise.resolve(Response.json({ accessToken: 'token', expiresAt: '2999-01-01T00:00:00Z' }))
    }
    return Promise.resolve(new Response('{}', { status: 401 }))
  })
}

describe('AppRoutes', () => {
  beforeAll(async () => {
    await Promise.all([
      import('./components/Chat/ChatWidget'),
      import('./pages/DashboardPage/DashboardPage'),
      import('./pages/ExerciseDetailsPage/ExerciseDetailsPage'),
      import('./pages/ExercisesPage/ExercisesPage'),
      import('./pages/ProgressionPage/ProgressionPage'),
      import('./pages/HistoryPage/HistoryPage'),
      import('./pages/SettingsPage/SettingsPage'),
      import('./pages/SplitPage/SplitPage'),
      import('./pages/WorkoutExecutionPage/WorkoutExecutionPage'),
      import('./pages/WorkoutsPage/WorkoutsPage'),
    ])
  }, 60_000)

  beforeEach(() => {
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    vi.mocked(searchExercises).mockResolvedValue({ items: [], page: 1, pageSize: 24, totalCount: 0 })
    vi.mocked(getExercise).mockResolvedValue({
      id: '0199e0a1-7c3e-7b5a-9d2f-3f6f0c1a2b3c',
      name: 'Bench Press',
      mainMuscle: 'Chest',
      secondaryMuscles: [],
      movementPattern: 'Push',
      setup: 'Set up.',
      execution: 'Do it.',
      equipment: 'Barbell',
      difficulty: 'Intermediate',
      description: null,
      youtubeLink: null,
      isCustom: false,
      isArchived: false,
      note: null,
    })
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [], page: 1, pageSize: 10, totalCount: 0 })
    vi.mocked(getSplit).mockResolvedValue([])
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: null,
      workoutId: null,
      startedAt: null,
      readiness: null,
      exercises: [],
    })
    vi.mocked(getSessionHistory).mockResolvedValue({ items: [], days: [], page: 1, pageSize: 5, totalCount: 0 })
    vi.mocked(getUserProfile).mockResolvedValue({
      id: 'u1',
      firstName: 'Rafael',
      lastName: null,
      email: 'r@example.com',
      weightUnit: WeightUnit.Kilograms,
      defaultRestTimeSeconds: 90,
      trainingLevel: null,
    })
    givenRestorableSession()
    window.scrollTo = vi.fn()
    Element.prototype.scrollIntoView = vi.fn()
  })

  afterEach(() => {
    cleanup()
    localStorage.clear()
    setAccessToken(null)
    vi.resetAllMocks()
  })

  it.each([
    ['/exercises', 'Library'],
    ['/exercises/0199e0a1-7c3e-7b5a-9d2f-3f6f0c1a2b3c', 'Bench Press'],
    ['/workouts', 'Workouts'],
    ['/split', 'Split'],
    ['/workout', 'Rest day'],
    ['/workout/old-session', 'Rest day'],
    ['/workout-execution', 'Rest day'],
    ['/progress', 'Progress'],
    ['/history', 'Workout history'],
    ['/settings', 'Settings'],
    ['/nowhere', 'Page not found'],
  ])('renders %s', async (path, heading) => {
    renderAt(path)

    expect(await screen.findByRole('heading', { level: 1, name: heading })).toBeInTheDocument()
  })

  it.each(['/exercises', '/workouts', '/split', '/progress', '/history', '/settings'])(
    'gives the page of %s the shared page class',
    async (path) => {
      const { container } = renderAt(path)
      await screen.findByRole('heading', { level: 1 })

      expect(container.querySelector('main')).toHaveClass('page')
    },
  )

  describe('workout history', () => {
    const date = new Date(2026, 10, 18, 18, 0)
    const entry = { id: 'session', workoutName: 'Upper Body A', startedAt: date.toISOString(), durationSeconds: 3240 }
    let deleted: boolean

    beforeEach(() => {
      deleted = false
      vi.useFakeTimers({ toFake: ['Date'] })
      vi.setSystemTime(date)
      vi.mocked(getSessionHistory).mockImplementation((_from, _to, page) =>
        Promise.resolve({
          items: deleted ? [] : [entry],
          days: deleted ? [] : [{ date: '2026-11-18', count: 1 }],
          page,
          pageSize: 5,
          totalCount: deleted ? 0 : 6,
        }),
      )
      vi.mocked(getSessionDetail).mockResolvedValue({
        ...entry,
        exercises: [
          {
            exerciseId: 'bench',
            exerciseName: 'Bench Press',
            sets: [{ setNumber: 1, reps: 8, weightKg: 60, repsInReserve: null }],
          },
        ],
      })
    })

    afterEach(() => {
      vi.useRealTimers()
    })

    it('returns to page one when filtering by a calendar day', async () => {
      const user = userEvent.setup()
      renderAt('/history')

      await user.click(await screen.findByRole('button', { name: 'Next' }))
      expect(await screen.findByText('Page 2 of 2')).toBeInTheDocument()
      await user.click(await screen.findByRole('button', { name: /1 workout$/ }))

      expect(await screen.findByText('Page 1 of 2')).toBeInTheDocument()
      expect(getSessionHistory).toHaveBeenCalledWith('2026-11-18', '2026-11-19', 1, expect.any(AbortSignal))
    })

    it('corrects a logged set and shows the updated values', async () => {
      const user = userEvent.setup()
      vi.mocked(saveCorrectedSets).mockResolvedValue(undefined)
      renderAt('/history')

      await user.click(await screen.findByRole('button', { name: /Upper Body A/ }))
      await user.click(await screen.findByRole('button', { name: 'Edit sets' }))
      const reps = screen.getByRole('spinbutton', { name: 'Bench Press set 1 reps' })
      await user.clear(reps)
      await user.type(reps, '10')
      vi.mocked(getSessionDetail).mockResolvedValue({
        ...entry,
        exercises: [
          {
            exerciseId: 'bench',
            exerciseName: 'Bench Press',
            sets: [{ setNumber: 1, reps: 10, weightKg: 60, repsInReserve: null }],
          },
        ],
      })
      await user.click(screen.getByRole('button', { name: 'Save changes' }))

      expect(saveCorrectedSets).toHaveBeenCalledWith(
        'session',
        'bench',
        [{ reps: 10, weightKg: 60, repsInReserve: null }],
        [{ reps: 8, weightKg: 60, repsInReserve: null }],
      )
      expect(await screen.findByRole('cell', { name: '10' })).toBeInTheDocument()
    })

    it('removes the session after confirmation', async () => {
      const user = userEvent.setup()
      vi.mocked(deleteSession).mockImplementation(() => {
        deleted = true
        return Promise.resolve()
      })
      renderAt('/history')
      await user.click(await screen.findByRole('button', { name: /Upper Body A/ }))
      await user.click(await screen.findByRole('button', { name: 'Delete session' }))
      await user.click(screen.getByRole('button', { name: 'Cancel' }))
      expect(deleteSession).not.toHaveBeenCalled()

      await user.click(screen.getByRole('button', { name: 'Delete session' }))
      const confirmation = screen.getByRole('dialog', { name: 'Delete this session?' })
      await user.click(within(confirmation).getByRole('button', { name: 'Delete session' }))

      expect(await screen.findByText('No workouts logged this month.')).toBeInTheDocument()
      expect(deleteSession).toHaveBeenCalledOnce()
    })
  })

  it('links the not found page back home', async () => {
    renderAt('/nowhere')

    expect(await screen.findByRole('link', { name: 'Go to home' })).toHaveAttribute('href', '/')
  })

  it.each([
    ['/login', 'Welcome back'],
    ['/register', 'Create account'],
  ])('renders %s for guests', async (path, heading) => {
    localStorage.clear()
    setAccessToken(null)
    renderAt(path)

    expect(await screen.findByRole('heading', { level: 1, name: heading })).toBeInTheDocument()
  })

  it('mirrors the background glow on the register page only', async () => {
    localStorage.clear()
    setAccessToken(null)
    const { container, unmount } = renderAt('/register')
    await screen.findByRole('heading', { level: 1, name: 'Create account' })
    expect(container.querySelector('.app-shell--mirrored')).not.toBeNull()
    unmount()

    const login = renderAt('/login')
    await login.findByRole('heading', { level: 1, name: 'Welcome back' })
    expect(login.container.querySelector('.app-shell--mirrored')).toBeNull()
  })

  it('scrolls to the top on navigation', async () => {
    renderAt('/exercises')
    await screen.findByRole('heading', { level: 1, name: 'Library' })

    expect(window.scrollTo).toHaveBeenCalledWith({ top: 0, left: 0, behavior: 'instant' })
  })

  it('announces a page change and moves the focus to the new page', async () => {
    renderAt('/workouts')
    await screen.findByRole('heading', { level: 1, name: 'Workouts' })
    const region = document.querySelector('.app-shell__page')
    expect(region).not.toHaveFocus()
    expect(screen.queryByText('Split · GymRat')).not.toBeInTheDocument()

    await userEvent.click(screen.getAllByRole('link', { name: 'Split' })[0])

    await screen.findByRole('heading', { level: 1, name: 'Split' })
    expect(region).toHaveFocus()
    expect(screen.getByText('Split · GymRat')).toHaveAttribute('role', 'status')
    expect(region).not.toHaveAccessibleName()
    expect(region).not.toHaveAttribute('role')
  })

  it('stays quiet when the first address redirects before the user did anything', async () => {
    renderAt('/workout-execution')
    await screen.findByRole('heading', { level: 1, name: 'Rest day' })

    expect(document.querySelector('.app-shell__page')).not.toHaveFocus()
    expect(screen.queryByText('Workout · GymRat')).not.toBeInTheDocument()
  })

  it('leaves the focus alone when the address changes inside a workout', async () => {
    renderAt('/workout/old-session')
    await screen.findByRole('heading', { level: 1, name: 'Rest day' })

    expect(document.querySelector('.app-shell__page')).not.toHaveFocus()
    expect(screen.queryByText('Workout · GymRat')).not.toBeInTheDocument()
  })

  it('goes back to the library from an exercise opened directly', async () => {
    renderAt('/exercises/0199e0a1-7c3e-7b5a-9d2f-3f6f0c1a2b3c')

    await userEvent.click(await screen.findByRole('button', { name: 'Back' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Library' })).toBeInTheDocument()
  })

  it('shows the landing page to guests and the dashboard to members', async () => {
    localStorage.clear()
    setAccessToken(null)
    const guest = renderAt('/')
    expect(
      await guest.findByRole('heading', { level: 1, name: 'Log workouts. Get stronger. Stay motivated.' }),
    ).toBeInTheDocument()
    guest.unmount()

    givenRestorableSession()
    renderAt('/')
    expect(await screen.findByRole('heading', { level: 1, name: 'Let’s set up your first week' })).toBeInTheDocument()
  })

  it('sends guests from a member page to the login page', async () => {
    localStorage.clear()
    setAccessToken(null)

    renderAt('/workouts')

    expect(await screen.findByRole('heading', { level: 1, name: 'Welcome back' })).toBeInTheDocument()
    expect(screen.queryByText(/session expired/i)).not.toBeInTheDocument()
  })

  it('returns to the requested page after logging in', async () => {
    localStorage.clear()
    setAccessToken(null)
    vi.mocked(login).mockResolvedValue({ accessToken: 'token', expiresAt: '2999-01-01T00:00:00Z' })
    renderAt('/split')

    await userEvent.type(await screen.findByLabelText('Email'), 'r@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'secret-pass')
    await userEvent.click(screen.getByRole('button', { name: 'Log in' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Split' })).toBeInTheDocument()
  })

  it('explains an expired session on the home page too', async () => {
    const fetchSpy = rejectAfterRestoring()
    vi.mocked(getSplit).mockImplementation(() => apiClient.get('/api/split'))
    renderAt('/')

    expect(await screen.findByText(/Your session expired/)).toBeInTheDocument()
    fetchSpy.mockRestore()
  })

  it('shows the member navigation on member pages', async () => {
    renderAt('/workouts')

    const main = within(await screen.findByRole('navigation', { name: 'Main' }))
    expect(screen.getByRole('navigation', { name: 'Sections' })).toBeInTheDocument()
    expect(main.getByRole('link', { name: 'Workouts' })).toHaveAttribute('aria-current', 'page')
  })

  it('sets the page title from the route', async () => {
    renderAt('/split')
    await screen.findByRole('heading', { level: 1, name: 'Split' })

    expect(document.title).toBe('Split · GymRat')
  })

  it('returns to the login page with a notice when the server rejects the session', async () => {
    const fetchSpy = rejectAfterRestoring()
    vi.mocked(getWorkoutSummaries).mockImplementation(() => apiClient.get('/api/workouts'))
    renderAt('/workouts')

    expect(await screen.findByText(/Your session expired/)).toBeInTheDocument()
    fetchSpy.mockRestore()
  })
})
