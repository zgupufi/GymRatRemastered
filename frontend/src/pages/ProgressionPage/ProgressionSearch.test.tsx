import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import { searchExercises, type Exercise } from '../../api/exercises'
import { getExerciseProgress } from '../../api/progress'
import { getSplit } from '../../api/split'
import { getWorkout } from '../../api/workouts'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ProgressionPage } from './ProgressionPage'

vi.mock('../../api/exercises')
vi.mock('../../api/progress')
vi.mock('../../api/split')
vi.mock('../../api/workouts')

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

const auth: AuthApi = {
  status: 'authenticated',
  sessionExpired: false,
  user: {
    id: 'user-1',
    firstName: 'Rafael',
    lastName: null,
    email: 'r@example.com',
    weightUnit: WeightUnit.Kilograms,
    defaultRestTimeSeconds: 60,
    trainingLevel: null,
  },
  login: vi.fn(),
  register: vi.fn(),
  logout: vi.fn(),
  updateSettings: vi.fn(),
}

const wait = (ms: number) => act(() => new Promise<void>((resolve) => setTimeout(resolve, ms)))

describe('Progress exercise search with the real delay', () => {
  beforeEach(() => {
    vi.mocked(getSplit).mockResolvedValue([])
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w1', name: 'Push day', exercises: [] })
    vi.mocked(getExerciseProgress).mockResolvedValue({ points: [], omittedDays: 0 })
    vi.mocked(searchExercises).mockResolvedValue({ items: [bench], page: 1, pageSize: 6, totalCount: 1 })
    render(
      <MemoryRouter>
        <AuthContext.Provider value={auth}>
          <ProgressionPage />
        </AuthContext.Provider>
      </MemoryRouter>,
    )
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('keeps the list after a trailing space', async () => {
    const input = screen.getByLabelText('Exercise')
    await userEvent.type(input, 'bench')
    await screen.findByRole('list', { name: 'Matching exercises' })

    await userEvent.type(input, ' ')
    await wait(600)

    expect(screen.getByRole('list', { name: 'Matching exercises' })).toBeInTheDocument()
    expect(screen.queryByText('Searching…')).not.toBeInTheDocument()
    expect(searchExercises).toHaveBeenCalledOnce()
  })

  it('keeps the list when a letter is typed and deleted within the delay', async () => {
    const input = screen.getByLabelText('Exercise')
    await userEvent.type(input, 'bench')
    await screen.findByRole('list', { name: 'Matching exercises' })

    await userEvent.type(input, 'x{Backspace}')
    await wait(600)

    expect(screen.getByRole('list', { name: 'Matching exercises' })).toBeInTheDocument()
    expect(searchExercises).toHaveBeenCalledOnce()
  })
})
