import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/client'
import {
  archiveCustomExercise,
  getExercise,
  restoreCustomExercise,
  updateCustomExercise,
  type Exercise,
} from '../../api/exercises'
import { getAllWorkoutSummaries } from '../../api/workouts'
import { ToastProvider } from '../../components/ui/Toast'
import { ExerciseDetailsPage } from './ExerciseDetailsPage'
import { expectNoA11yViolations } from '../../test/a11y'

vi.mock('../../api/exercises', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../api/exercises')>()),
  getExercise: vi.fn(),
  updateCustomExercise: vi.fn(),
  archiveCustomExercise: vi.fn(),
  restoreCustomExercise: vi.fn(),
}))
vi.mock('../../api/workouts')

const benchPress: Exercise = {
  id: 'e1',
  name: 'Bench Press',
  mainMuscle: 'Chest',
  secondaryMuscles: ['Triceps', 'FrontDeltoids'],
  equipment: 'Barbell',
  difficulty: 'Intermediate',
  movementPattern: 'Push',
  setup: 'Plant your feet and grip the bar.',
  execution: 'Lower the bar to your chest and press it up.',
  description: 'Keep your feet planted.',
  youtubeLink: 'https://www.youtube.com/watch?v=abc123',
  isCustom: false,
  isArchived: false,
  note: null,
}

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/exercises/e1']}>
      <ToastProvider>
        <Routes>
          <Route path="exercises" element={<h1>Library</h1>} />
          <Route path="exercises/:id" element={<ExerciseDetailsPage />} />
        </Routes>
      </ToastProvider>
    </MemoryRouter>,
  )
}

describe('ExerciseDetailsPage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('updates a custom exercise and archives it after confirmation', async () => {
    const custom = { ...benchPress, isCustom: true, note: 'Use a narrow grip.' }
    vi.mocked(getExercise).mockResolvedValue(custom)
    vi.mocked(updateCustomExercise)
      .mockRejectedValueOnce(new Error('Try again'))
      .mockResolvedValueOnce({ ...custom, note: 'Use a neutral grip.' })
    renderPage()

    expect(await screen.findByText('Use a narrow grip.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Edit' }))
    const editor = within(await screen.findByRole('dialog', { name: 'Edit custom exercise' }))
    const note = editor.getByRole('textbox', { name: /Note/ })
    await userEvent.clear(note)
    await userEvent.type(note, 'Use a neutral grip.')
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }))
    expect(await editor.findByRole('alert')).toBeInTheDocument()
    expect(note).toHaveValue('Use a neutral grip.')
    await userEvent.click(editor.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText('Use a neutral grip.')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Archive' }))
    const confirmation = within(await screen.findByRole('dialog', { name: 'Archive custom exercise?' }))
    expect(confirmation.getByText(/Your logged sets and progress will stay available/)).toBeInTheDocument()
    await userEvent.click(confirmation.getByRole('button', { name: 'Archive exercise' }))
    expect(await screen.findByRole('heading', { name: 'Library' })).toBeInTheDocument()
    expect(archiveCustomExercise).toHaveBeenCalledWith(custom.id)
  })

  it('restores an archived custom exercise and brings the normal buttons back', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, isCustom: true, isArchived: true })
    vi.mocked(restoreCustomExercise).mockResolvedValue(undefined)
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Restore' }))

    expect(restoreCustomExercise).toHaveBeenCalledWith(benchPress.id)
    expect(await screen.findByRole('button', { name: 'Edit' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Archive' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Restore' })).not.toBeInTheDocument()
  })

  it('shows only Restore on an archived custom exercise', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, isCustom: true, isArchived: true })
    renderPage()

    await screen.findByRole('button', { name: 'Restore' })
    expect(screen.getAllByRole('button').map((button) => button.textContent)).toEqual(['Back', 'Restore'])
  })

  it('shows the message when restoring fails', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, isCustom: true, isArchived: true })
    vi.mocked(restoreCustomExercise).mockRejectedValue(new ApiError(0, 'Network request failed'))
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Restore' }))

    expect(await screen.findAllByRole('alert')).not.toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Restore' })).toBeInTheDocument()
  })

  it('shows the reason when restoring is refused because the name is taken', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, isCustom: true, isArchived: true })
    vi.mocked(restoreCustomExercise).mockRejectedValue(
      new ApiError(409, 'You already have an exercise with this name.', 'BLException_ExercisesService_NameTaken'),
    )
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Restore' }))

    expect(await screen.findByText('You already have an exercise with this name.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Restore' })).toBeEnabled()
  })

  it('never offers Restore on a catalogue exercise', async () => {
    vi.mocked(getExercise).mockResolvedValue(benchPress)
    renderPage()

    await screen.findByRole('heading', { level: 1, name: 'Bench Press' })
    expect(screen.queryByRole('button', { name: 'Restore' })).not.toBeInTheDocument()
  })

  it('tells the user in the archive dialog that it can be undone', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, isCustom: true })
    renderPage()

    await userEvent.click(await screen.findByRole('button', { name: 'Archive' }))

    expect(screen.getByText('You can restore it later from its page.')).toBeInTheDocument()
  })

  it('shows an archived exercise without edit, archive or add actions', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, isCustom: true, isArchived: true })
    renderPage()

    expect(await screen.findByText('Archived')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Edit|Archive|Add to workout/ })).not.toBeInTheDocument()
  })

  it('links to the progress chart, also for an archived exercise', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, isCustom: true, isArchived: true })
    renderPage()

    expect(await screen.findByRole('link', { name: 'View progress' })).toHaveAttribute(
      'href',
      `/progress?exercise=${benchPress.id}`,
    )
  })

  it('shows the exercise with its video, facts and steps', async () => {
    vi.mocked(getExercise).mockResolvedValue(benchPress)

    renderPage()

    expect(screen.getByText('Loading exercise…')).toBeInTheDocument()
    expect(await screen.findByRole('heading', { level: 1, name: 'Bench Press' })).toBeInTheDocument()
    expect(screen.getByText('Intermediate')).toHaveClass('difficulty-chip--intermediate')
    expect(screen.getByTitle('Bench Press demo')).toHaveAttribute('src', 'https://www.youtube.com/embed/abc123')
    expect(screen.getByText('Triceps, Front Deltoids')).toBeInTheDocument()
    expect(screen.getByText('Barbell')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Setup' })).toBeInTheDocument()
    expect(screen.getByText(/Keep your feet planted\./)).toBeInTheDocument()
  })

  it('falls back when there is no video, secondary muscle or difficulty', async () => {
    vi.mocked(getExercise).mockResolvedValue({
      ...benchPress,
      youtubeLink: null,
      secondaryMuscles: [],
      description: null,
    })

    renderPage()

    expect(await screen.findByText('Demo video unavailable')).toBeInTheDocument()
    expect(screen.getByText('—')).toBeInTheDocument()
  })

  it('hides the steps that have no text', async () => {
    vi.mocked(getExercise).mockResolvedValue({ ...benchPress, setup: null, execution: null, description: null })

    renderPage()

    expect(await screen.findByRole('heading', { name: 'Bench Press' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Setup' })).toBeNull()
    expect(screen.queryByRole('heading', { name: 'Execution' })).toBeNull()
  })

  it('shows a not-found message', async () => {
    vi.mocked(getExercise).mockRejectedValue(new ApiError(404, 'missing'))

    renderPage()

    expect(await screen.findByRole('heading', { level: 1, name: 'Exercise not found.' })).toBeInTheDocument()
  })

  it('shows an error for other failures', async () => {
    vi.mocked(getExercise).mockRejectedValue(new ApiError(500, 'boom'))

    renderPage()

    expect(await screen.findByRole('heading', { level: 1, name: 'Could not load exercise' })).toBeInTheDocument()
    expect(screen.getByText(/The server ran into an issue/)).toBeInTheDocument()
  })

  it('opens the workout chooser', async () => {
    vi.mocked(getExercise).mockResolvedValue(benchPress)
    vi.mocked(getAllWorkoutSummaries).mockResolvedValue([])

    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: '+ Add to workout' }))

    expect(await screen.findByRole('dialog', { name: 'Choose workout' })).toBeInTheDocument()
    expect(await screen.findByText('No workouts available. Create one in Workouts page!')).toBeInTheDocument()
  })

  it('ignores an aborted request after unmounting', async () => {
    let rejectRequest: (reason: unknown) => void = () => {}
    vi.mocked(getExercise).mockReturnValue(
      new Promise<Exercise>((_, reject) => {
        rejectRequest = reject
      }),
    )

    const { unmount } = renderPage()
    unmount()
    rejectRequest(new DOMException('aborted', 'AbortError'))
    await Promise.resolve()

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('has no accessibility violations', async () => {
    vi.mocked(getExercise).mockResolvedValue(benchPress)
    renderPage()
    await screen.findByRole('heading', { level: 1, name: 'Bench Press' })

    await expectNoA11yViolations()
  })
})
