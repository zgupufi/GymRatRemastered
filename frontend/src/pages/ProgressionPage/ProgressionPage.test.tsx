import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, useLocation, useNavigate } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/client'
import { getExercise, searchExercises, type Exercise } from '../../api/exercises'
import { getExerciseProgress, type ProgressPoint } from '../../api/progress'
import { getSessionDetail, getSessionHistory } from '../../api/sessionHistory'
import { getSplit } from '../../api/split'
import { getWorkout, type Workout } from '../../api/workouts'
import { WeightUnit } from '../../api/auth'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ProgressionPage } from './ProgressionPage'
import { expectNoA11yViolations } from '../../test/a11y'

vi.mock('../../api/exercises')
vi.mock('../../api/progress')
vi.mock('../../api/sessionHistory')
vi.mock('../../api/split')
vi.mock('../../api/workouts')
vi.mock('../../hooks/useDebouncedValue', () => ({ useDebouncedValue: <T,>(value: T) => value }))

const bench: Exercise = {
  id: 'e1',
  name: 'Bench Press',
  mainMuscle: 'Chest',
  secondaryMuscles: [],
  equipment: 'Barbell',
  difficulty: 'Beginner',
  movementPattern: 'Push',
  setup: 'Set up.',
  execution: 'Do it.',
  description: null,
  youtubeLink: null,
  isCustom: false,
  isArchived: false,
  note: null,
}
const fly: Exercise = { ...bench, id: 'e2', name: 'Cable Fly' }

const workout: Workout = {
  id: 'w1',
  name: 'Push day',
  exercises: [
    { order: 1, targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3, weightStepKg: 2.5, exercise: bench },
    { order: 2, targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3, weightStepKg: 2.5, exercise: fly },
  ],
}

const twoSessions: ProgressPoint[] = [
  { date: '2026-10-10', bestSet: { reps: 6, weightKg: 80 }, estimatedOneRepMax: 96, isLowConfidence: false },
  { date: '2026-11-07', bestSet: { reps: 6, weightKg: 90 }, estimatedOneRepMax: 108, isLowConfidence: false },
]

function authValue(weightUnit: WeightUnit): AuthApi {
  return {
    status: 'authenticated',
    sessionExpired: false,
    user: {
      id: 'u1',
      firstName: 'Rafael',
      lastName: null,
      email: 'r@example.com',
      weightUnit,
      defaultRestTimeSeconds: 60,
      trainingLevel: null,
    },
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn(),
    updateSettings: vi.fn(),
  }
}

function Where() {
  const location = useLocation()
  const navigate = useNavigate()
  return (
    <>
      <output aria-label="address">{location.search}</output>
      <button type="button" onClick={() => void navigate(-1)}>
        History back
      </button>
    </>
  )
}

function renderPage(unit: WeightUnit = WeightUnit.Kilograms, path = '/progress') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <AuthContext.Provider value={authValue(unit)}>
        <ProgressionPage />
        <Where />
      </AuthContext.Provider>
    </MemoryRouter>,
  )
}

const WEDNESDAY = new Date(2026, 10, 4, 12)
const SUNDAY = new Date(2026, 10, 8, 12)

function splitWithToday(workoutId: string | null, today = 3) {
  return Array.from({ length: 7 }, (_, index) => ({
    day: index + 1,
    workout:
      workoutId && index + 1 === today
        ? { id: workoutId, name: 'Push day', exerciseCount: 2, mainMuscles: ['Chest'] }
        : null,
  }))
}

describe('ProgressionPage', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'], now: WEDNESDAY })
    vi.mocked(getSplit).mockResolvedValue(splitWithToday('w1'))
    vi.mocked(getWorkout).mockResolvedValue(workout)
    vi.mocked(searchExercises).mockResolvedValue({ items: [bench, fly], page: 1, pageSize: 6, totalCount: 2 })
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: twoSessions, omittedDays: 0 })
    vi.mocked(getSessionHistory).mockResolvedValue({ items: [], days: [], page: 1, pageSize: 5, totalCount: 0 })
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.resetAllMocks()
  })

  it('treats Sunday as the seventh split day', async () => {
    vi.setSystemTime(SUNDAY)
    vi.mocked(getSplit).mockResolvedValue(splitWithToday('w1', 7))

    renderPage()

    expect(await screen.findByRole('button', { name: 'Bench Press' })).toBeInTheDocument()
  })

  it("suggests exercises from today's workout and charts the chosen one", async () => {
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect(getExerciseProgress).toHaveBeenCalledWith('e1', expect.any(AbortSignal), 'OneYear')
    expect(await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })).toBeInTheDocument()
    expect(screen.getByText('108 kg')).toBeInTheDocument()
    expect(screen.getByText('+12 kg')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Bench Press' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('shows no suggestions when nothing is planned for today', async () => {
    vi.mocked(getSplit).mockResolvedValue(splitWithToday(null))

    renderPage()

    await waitFor(() => expect(getSplit).toHaveBeenCalled())
    expect(screen.queryByText(/today.s workout/i)).not.toBeInTheDocument()
    expect(getWorkout).not.toHaveBeenCalled()
  })

  it('ignores a failing split lookup', async () => {
    vi.mocked(getSplit).mockRejectedValue(new Error('down'))

    renderPage()

    await waitFor(() => expect(getSplit).toHaveBeenCalled())
    expect(screen.queryByText(/today.s workout/i)).not.toBeInTheDocument()
  })

  it('searches by name and picks a suggestion', async () => {
    renderPage()

    await userEvent.type(screen.getByLabelText('Exercise'), 'fly')

    expect(searchExercises).toHaveBeenLastCalledWith(
      { term: 'fly', pageSize: 6, includeArchived: true },
      expect.any(AbortSignal),
    )
    await userEvent.click(await screen.findByRole('button', { name: /Cable Fly\s*Chest/ }))

    expect(screen.getByLabelText('Exercise')).toHaveValue('Cable Fly')
    expect(await screen.findByRole('group', { name: /Cable Fly/ })).toBeInTheDocument()
    expect(screen.queryByRole('list', { name: 'Matching exercises' })).not.toBeInTheDocument()
  })

  it('reports when no exercise matches', async () => {
    vi.mocked(searchExercises).mockResolvedValue({ items: [], page: 1, pageSize: 6, totalCount: 0 })
    renderPage()

    await userEvent.type(screen.getByLabelText('Exercise'), 'zzz')

    expect(await screen.findByText('No exercises found.')).toBeInTheDocument()
  })

  it('reports a failing search', async () => {
    vi.mocked(searchExercises).mockRejectedValue(new Error('down'))
    renderPage()

    await userEvent.type(screen.getByLabelText('Exercise'), 'a')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not search exercises')
  })

  it('clears the selection when the search text changes', async () => {
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))
    await screen.findByRole('group', { name: /Bench Press/ })

    await userEvent.type(screen.getByLabelText('Exercise'), 's')

    expect(screen.queryByRole('group', { name: /Bench Press/ })).not.toBeInTheDocument()
    expect(await screen.findByRole('list', { name: 'Matching exercises' })).toBeInTheDocument()
  })

  it('shows the summary in the chosen unit without rounding to whole numbers', async () => {
    vi.mocked(getExerciseProgress).mockResolvedValue({
      points: [
        { date: '2026-10-10', bestSet: { reps: 6, weightKg: 60 }, estimatedOneRepMax: 60, isLowConfidence: false },
        { date: '2026-11-07', bestSet: { reps: 6, weightKg: 62.5 }, estimatedOneRepMax: 62.5, isLowConfidence: false },
      ],
      omittedDays: 0,
    })
    renderPage(WeightUnit.Pounds)

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect(await screen.findByText('138 lbs')).toBeInTheDocument()
    expect(screen.getByText('+5.5 lbs')).toBeInTheDocument()
    expect(screen.getByText('Estimated 1 rep max, lbs')).toBeInTheDocument()
  })

  it('keeps half kilograms in the summary', async () => {
    vi.mocked(getExerciseProgress).mockResolvedValue({
      points: [
        { date: '2026-10-10', bestSet: { reps: 6, weightKg: 60 }, estimatedOneRepMax: 60, isLowConfidence: false },
        { date: '2026-11-07', bestSet: { reps: 6, weightKg: 62.5 }, estimatedOneRepMax: 62.5, isLowConfidence: false },
      ],
      omittedDays: 0,
    })
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect((await screen.findAllByText('62.5 kg')).length).toBeGreaterThan(0)
  })

  it('explains a single session', async () => {
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: [twoSessions[0]], omittedDays: 0 })
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect(await screen.findByText(/Log one more session/)).toBeInTheDocument()
    expect(screen.queryByRole('group')).not.toBeInTheDocument()
  })

  it('explains when there is no data', async () => {
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: [], omittedDays: 0 })
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect(await screen.findByText('No sessions in this period')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Show all' }))
    expect(await screen.findByText('No data yet')).toBeInTheDocument()
    expect(getExerciseProgress).toHaveBeenLastCalledWith('e1', expect.any(AbortSignal), 'All')
  })

  it('opens the chart of the exercise in the address without a tap', async () => {
    vi.mocked(getExercise).mockResolvedValue(bench)

    renderPage(WeightUnit.Kilograms, '/progress?exercise=e1&range=ThreeMonths')

    expect(await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })).toBeInTheDocument()
    expect(getExerciseProgress).toHaveBeenCalledWith('e1', expect.any(AbortSignal), 'ThreeMonths')
    expect(screen.getByText('Since 10 Oct 2026')).toBeInTheDocument()
  })

  it('goes back to the previous exercise', async () => {
    vi.mocked(getExercise).mockImplementation((id) => Promise.resolve(id === 'e1' ? bench : fly))
    renderPage(WeightUnit.Kilograms, '/progress?exercise=e1')
    await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })

    await userEvent.click(await screen.findByRole('button', { name: 'Cable Fly' }))
    await screen.findByRole('group', { name: /Estimated one rep max of Cable Fly/ })
    await userEvent.click(screen.getByRole('button', { name: 'History back' }))

    expect(await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })).toBeInTheDocument()
  })

  it('says the estimate is not available for an assisted exercise', async () => {
    vi.mocked(getExercise).mockResolvedValue(bench)
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: [], omittedDays: 3, isAssisted: true })

    renderPage(WeightUnit.Kilograms, '/progress?exercise=e1')

    expect(await screen.findByText('Not available for assisted exercises')).toBeInTheDocument()
    expect(screen.queryByText('Not enough data to estimate')).not.toBeInTheDocument()
  })

  it('shows Exercise not found for an unknown id instead of a spinner', async () => {
    vi.mocked(getExercise).mockRejectedValue(new ApiError(404, 'missing'))

    renderPage(WeightUnit.Kilograms, '/progress?exercise=nope')

    expect(await screen.findByText('Exercise not found.')).toBeInTheDocument()
    expect(screen.queryByText('Loading progress…')).not.toBeInTheDocument()
    expect(getExerciseProgress).not.toHaveBeenCalled()
  })

  it('offers Try again when the exercise cannot be loaded for another reason', async () => {
    vi.mocked(getExercise).mockRejectedValueOnce(new ApiError(0, 'Network request failed')).mockResolvedValue(bench)

    renderPage(WeightUnit.Kilograms, '/progress?exercise=e1')
    expect(await screen.findByText('Could not load this exercise')).toBeInTheDocument()
    expect(screen.queryByText('Exercise not found.')).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })).toBeInTheDocument()
  })

  it('keeps the open chart one step back when the search text is changed', async () => {
    vi.mocked(getExercise).mockResolvedValue(bench)
    renderPage(WeightUnit.Kilograms, '/progress?exercise=e1')
    await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })

    await userEvent.type(screen.getByLabelText('Exercise'), 'x')
    await userEvent.click(screen.getByRole('button', { name: 'History back' }))

    expect(await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })).toBeInTheDocument()
  })

  it('puts the choice and the period in the address', async () => {
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))
    expect(screen.getByLabelText('address')).toHaveTextContent('?exercise=e1')
    await userEvent.click(screen.getByRole('radio', { name: '3 months' }))

    expect(screen.getByLabelText('address')).toHaveTextContent('?exercise=e1&range=ThreeMonths')
    expect(getExerciseProgress).toHaveBeenLastCalledWith('e1', expect.any(AbortSignal), 'ThreeMonths')
  })

  it('changes from many points to few points without a crash', async () => {
    const many = Array.from({ length: 12 }, (_, index) => ({
      ...twoSessions[0],
      date: `2026-0${(index % 9) + 1}-1${index % 9}`,
    }))
    vi.mocked(getExerciseProgress).mockImplementation((_id, _signal, range) =>
      Promise.resolve({ points: range === 'ThreeMonths' ? twoSessions : many, omittedDays: 0 }),
    )
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))
    await screen.findByRole('group', { name: /over 12 sessions/ })

    await userEvent.click(screen.getByRole('radio', { name: '3 months' }))

    expect(await screen.findByRole('group', { name: /over 2 sessions/ })).toBeInTheDocument()
  })

  it('suggests the exercises of the last workout when nothing is planned today', async () => {
    vi.mocked(getSplit).mockResolvedValue(splitWithToday(null))
    vi.mocked(getSessionHistory).mockResolvedValue({
      items: [{ id: 's1', workoutName: 'Pull day', startedAt: '2026-11-02T10:00:00Z', durationSeconds: 3000 }],
      days: [],
      page: 1,
      pageSize: 5,
      totalCount: 1,
    })
    vi.mocked(getSessionDetail).mockResolvedValue({
      id: 's1',
      workoutName: 'Pull day',
      startedAt: '2026-11-02T10:00:00Z',
      durationSeconds: 3000,
      exercises: [{ exerciseId: 'e9', exerciseName: 'Barbell Row', sets: [] }],
    })
    renderPage()

    expect(await screen.findByRole('heading', { name: 'From your last workout' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Barbell Row' })).toBeInTheDocument()
  })

  it('says how many matches are not shown', async () => {
    vi.mocked(searchExercises).mockResolvedValue({ items: [bench, fly], page: 1, pageSize: 6, totalCount: 22 })
    renderPage()

    await userEvent.type(screen.getByLabelText('Exercise'), 'press')

    expect(await screen.findByText('2 of 22 shown. Keep typing to narrow it down.')).toBeInTheDocument()
  })

  it('shows a negative change without a plus sign', async () => {
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: [twoSessions[1], twoSessions[0]], omittedDays: 0 })
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect(await screen.findByText('-12 kg')).toBeInTheDocument()
  })

  it('offers a retry when the progress fails to load', async () => {
    vi.mocked(getExerciseProgress).mockRejectedValueOnce(new Error('down'))
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('group', { name: /Bench Press/ })).toBeInTheDocument()
    expect(getExerciseProgress).toHaveBeenCalledTimes(2)
  })

  it('has no accessibility violations', async () => {
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))
    await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })

    await expectNoA11yViolations()
  })

  it('keeps the chart when the selected exercise is tapped again', async () => {
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))
    await screen.findByRole('group', { name: /Estimated one rep max of Bench Press/ })

    await userEvent.click(screen.getByRole('button', { name: 'Bench Press' }))

    expect(screen.getByRole('group', { name: /Estimated one rep max of Bench Press/ })).toBeInTheDocument()
    expect(screen.queryByText('Loading progress…')).not.toBeInTheDocument()
    expect(getExerciseProgress).toHaveBeenCalledOnce()
  })

  it('explains an exercise logged only with sets above 12 reps', async () => {
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: [], omittedDays: 2 })
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect(await screen.findByText(/can.t be estimated from sets above 12 reps/)).toBeInTheDocument()
  })

  it('notes the days left out of the chart', async () => {
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: twoSessions, omittedDays: 1 })
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Bench Press' }))

    expect(await screen.findByText(/Days without a usable set aren.t shown/)).toBeInTheDocument()
  })
})
