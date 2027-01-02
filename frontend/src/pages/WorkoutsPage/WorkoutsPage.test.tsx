import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { createCustomExercise, searchExercises, type Exercise } from '../../api/exercises'
import {
  createWorkout,
  deleteWorkout,
  getWorkout,
  getWorkoutSummaries,
  renameWorkout,
  replaceWorkoutExercises,
  type WorkoutSummary,
} from '../../api/workouts'
import { ActiveWorkoutContext, type ActiveWorkoutState } from '../../components/ActiveWorkout/ActiveWorkoutContext'
import { ToastProvider } from '../../components/ui/Toast'
import { resetDeletedWorkouts } from '../../components/Workouts/workoutSaveQueue'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'
import { ApiError } from '../../api/client'
import { WorkoutsPage } from './WorkoutsPage'
import { expectNoA11yViolations } from '../../test/a11y'

vi.mock('../../api/workouts')
vi.mock('../../api/exercises', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../api/exercises')>()),
  searchExercises: vi.fn(),
  createCustomExercise: vi.fn(),
}))
vi.mock('../../hooks/useDebouncedValue', () => ({ useDebouncedValue: <T,>(value: T) => value }))

const bench: Exercise = {
  id: 'e1',
  name: 'Bench Press',
  mainMuscle: 'Chest',
  secondaryMuscles: ['Triceps'],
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
const row: Exercise = { ...bench, id: 'e2', name: 'Barbell Row', mainMuscle: 'Back', secondaryMuscles: ['Lats'] }
const squat: Exercise = {
  ...bench,
  id: 'e3',
  name: 'Squat',
  mainMuscle: 'Legs',
  secondaryMuscles: [],
  equipment: 'Machine',
}

const push: WorkoutSummary = { id: 'w1', name: 'Push day', exerciseCount: 2, mainMuscles: ['Chest', 'Shoulders'] }
const pull: WorkoutSummary = { id: 'w2', name: 'Pull day', exerciseCount: 1, mainMuscles: ['Back'] }

function page(items: WorkoutSummary[], overrides: Partial<{ page: number; totalCount: number }> = {}) {
  return { items, page: 1, pageSize: 10, totalCount: items.length, ...overrides }
}

async function openMenu(name: string, item: 'Rename' | 'Delete') {
  await userEvent.click(await screen.findByRole('button', { name: 'More actions for ' + name }))
  await userEvent.click(screen.getByRole('menuitem', { name: item }))
}

async function expand(name = 'Push day') {
  await userEvent.click(await screen.findByRole('button', { name }))
}

function renderPage(active: ActiveWorkoutState = { status: 'none' }) {
  return render(
    <MemoryRouter>
      <ActiveWorkoutContext.Provider value={active}>
        <ToastProvider>
          <WorkoutsPage />
        </ToastProvider>
      </ActiveWorkoutContext.Provider>
    </MemoryRouter>,
  )
}

const scrollIntoView = vi.fn()

describe('WorkoutsPage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
    Element.prototype.scrollIntoView = scrollIntoView
  })

  beforeEach(() => {
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([push, pull]))
    vi.mocked(getWorkout).mockResolvedValue({
      id: 'w1',
      name: 'Push day',
      exercises: [
        { order: 2, targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3, weightStepKg: 2.5, exercise: row },
        { order: 1, targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2, weightStepKg: 2.5, exercise: bench },
      ],
    })
    vi.mocked(searchExercises).mockResolvedValue({ items: [bench, row, squat], page: 1, pageSize: 20, totalCount: 3 })
  })

  afterEach(() => {
    resetDeletedWorkouts()
    vi.resetAllMocks()
  })

  it('reloads the list when the coach changes workouts', async () => {
    renderPage()
    await screen.findByText('Push day')
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([push, pull, { ...push, id: 'w3', name: 'Leg day' }]))

    act(() => announceWorkoutsChanged())

    expect(await screen.findByText('Leg day')).toBeInTheDocument()
    expect(getWorkoutSummaries).toHaveBeenCalledTimes(2)
  })

  it('lists workout names without counts, muscles or a pager', async () => {
    renderPage()

    expect(await screen.findByText('Push day')).toBeInTheDocument()
    expect(screen.getByText('Pull day')).toBeInTheDocument()
    expect(screen.queryByText('Shoulders')).not.toBeInTheDocument()
    expect(screen.queryByText(/[0-9]+ exercises?/)).not.toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Workouts pages' })).not.toBeInTheDocument()
    expect(getWorkoutSummaries).toHaveBeenCalledWith(
      { term: '', sortBy: 'CreatedAt', direction: 'Descending', page: 1, pageSize: 10 },
      expect.any(AbortSignal),
    )
  })

  it('shows the empty state without workouts', async () => {
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([]))

    renderPage()

    expect(await screen.findByText('No workouts')).toBeInTheDocument()
  })

  it('shows an error with a retry', async () => {
    vi.mocked(getWorkoutSummaries).mockRejectedValueOnce(new Error('boom'))

    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('Push day')).toBeInTheDocument()
  })

  it('searches by name and shows when nothing matches', async () => {
    renderPage()
    await screen.findByText('Push day')
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([]))

    await userEvent.type(screen.getByRole('textbox', { name: 'Search workouts' }), 'zzz')

    expect(await screen.findByText('No workouts match “zzz”')).toBeInTheDocument()
    expect(getWorkoutSummaries).toHaveBeenLastCalledWith(
      expect.objectContaining({ term: 'zzz', page: 1 }),
      expect.any(AbortSignal),
    )
  })

  it('sorts by name', async () => {
    renderPage()
    await screen.findByText('Push day')

    await userEvent.click(screen.getByRole('radio', { name: 'Name A–Z' }))

    await waitFor(() =>
      expect(getWorkoutSummaries).toHaveBeenLastCalledWith(
        expect.objectContaining({ sortBy: 'Name', direction: 'Ascending' }),
        expect.any(AbortSignal),
      ),
    )
  })

  it('pages forward and back', async () => {
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([push], { totalCount: 12 }))
    renderPage()
    await screen.findByText('Push day')
    expect(screen.getByText('Showing 1–1 of 12 workouts')).toBeInTheDocument()

    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([push], { page: 2, totalCount: 12 }))
    await userEvent.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() =>
      expect(getWorkoutSummaries).toHaveBeenLastCalledWith(
        expect.objectContaining({ page: 2 }),
        expect.any(AbortSignal),
      ),
    )
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([push], { page: 1, totalCount: 12 }))
    await userEvent.click(await screen.findByRole('button', { name: 'Previous' }))

    await waitFor(() =>
      expect(getWorkoutSummaries).toHaveBeenLastCalledWith(
        expect.objectContaining({ page: 1 }),
        expect.any(AbortSignal),
      ),
    )
  })

  it('steps back a page when the current one becomes empty', async () => {
    vi.mocked(getWorkoutSummaries).mockResolvedValueOnce(page([push], { totalCount: 11 }))
    renderPage()
    await screen.findByText('Push day')
    vi.mocked(getWorkoutSummaries).mockResolvedValueOnce(page([], { page: 2, totalCount: 10 }))
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([push], { totalCount: 10 }))

    await userEvent.click(screen.getByRole('button', { name: 'Next' }))

    await waitFor(() => expect(getWorkoutSummaries).toHaveBeenCalledTimes(3))
    expect(getWorkoutSummaries).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1 }), expect.any(AbortSignal))
  })

  it('creates a workout and opens its editor', async () => {
    const created: WorkoutSummary = { id: 'w3', name: 'New workout - Oct 29', exerciseCount: 0, mainMuscles: [] }
    vi.mocked(createWorkout).mockResolvedValue({ id: 'w3' })
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w3', name: created.name, exercises: [] })
    renderPage()
    await screen.findByText('Push day')
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([created, push, pull]))

    await userEvent.click(screen.getByRole('button', { name: 'Create workout' }))

    expect(await screen.findByRole('textbox', { name: 'Search exercises' })).toBeInTheDocument()
    expect(screen.queryByRole('textbox', { name: 'Workout name' })).not.toBeInTheDocument()
    expect(createWorkout).toHaveBeenCalledWith(expect.stringMatching(/^New workout - /))
    expect(scrollIntoView).toHaveBeenCalledWith({ behavior: 'smooth', block: 'center' })
  })

  it('reports a failed creation', async () => {
    vi.mocked(createWorkout).mockRejectedValue(new Error('boom'))
    renderPage()
    await screen.findByText('Push day')

    await userEvent.click(screen.getByRole('button', { name: 'Create workout' }))

    expect(await screen.findByText('Could not create the workout. Try again.')).toBeInTheDocument()
  })

  it('renames a workout with Enter', async () => {
    vi.mocked(renameWorkout).mockResolvedValue()
    renderPage()
    await openMenu('Push day', 'Rename')

    const input = screen.getByRole('textbox', { name: 'Workout name' })
    await userEvent.clear(input)
    await userEvent.type(input, 'Chest day{Enter}')

    await waitFor(() => expect(renameWorkout).toHaveBeenCalledWith('w1', 'Chest day'))
    expect(screen.queryByRole('textbox', { name: 'Workout name' })).not.toBeInTheDocument()
  })

  it('leaves the name alone when it is unchanged or the rename is cancelled', async () => {
    renderPage()
    await openMenu('Push day', 'Rename')
    await userEvent.click(screen.getByRole('button', { name: 'Save name' }))
    await openMenu('Push day', 'Rename')
    await userEvent.type(screen.getByRole('textbox', { name: 'Workout name' }), 'x{Escape}')

    expect(renameWorkout).not.toHaveBeenCalled()
    expect(screen.getByText('Push day')).toBeInTheDocument()
  })

  it('does not rename to an empty name and reports a failed rename', async () => {
    vi.mocked(renameWorkout).mockRejectedValue(new Error('boom'))
    renderPage()
    await openMenu('Push day', 'Rename')
    const input = screen.getByRole('textbox', { name: 'Workout name' })

    await userEvent.clear(input)
    expect(screen.getByRole('button', { name: 'Save name' })).toBeDisabled()
    await userEvent.type(input, '{Enter}')
    expect(renameWorkout).not.toHaveBeenCalled()
    await userEvent.type(input, 'Legs')
    await userEvent.click(screen.getByRole('button', { name: 'Save name' }))

    expect(await screen.findByText('Could not rename the workout. Try again.')).toBeInTheDocument()
  })

  it('asks for confirmation before deleting', async () => {
    vi.mocked(deleteWorkout).mockResolvedValue()
    renderPage()
    await openMenu('Push day', 'Delete')

    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(deleteWorkout).not.toHaveBeenCalled()

    await openMenu('Push day', 'Delete')
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }))

    await waitFor(() => expect(deleteWorkout).toHaveBeenCalledWith('w1'))
  })

  it('focuses Cancel in the delete question and the menu button after it', async () => {
    renderPage()
    await openMenu('Push day', 'Delete')

    const cancel = within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancel' })
    expect(cancel).toHaveFocus()
    await userEvent.click(cancel)

    expect(screen.getByRole('button', { name: 'More actions for Push day' })).toHaveFocus()
  })

  it('cancels the delete question with Escape', async () => {
    renderPage()
    await openMenu('Push day', 'Delete')
    await userEvent.keyboard('{Escape}')

    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'More actions for Push day' })).toHaveFocus()
    expect(deleteWorkout).not.toHaveBeenCalled()
  })

  it('moves the focus to the page heading after a delete', async () => {
    vi.mocked(deleteWorkout).mockResolvedValue()
    renderPage()
    await openMenu('Push day', 'Delete')
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([pull]))
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }))

    await waitFor(() => expect(screen.queryByText('Push day')).not.toBeInTheDocument())
    expect(screen.getByRole('heading', { level: 1, name: 'Workouts' })).toHaveFocus()
  })

  it('goes on from the menu button when Tab closes the workout menu', async () => {
    const user = userEvent.setup()
    renderPage()
    const more = await screen.findByRole('button', { name: 'More actions for Push day' })
    await user.click(more)
    await user.tab({ shift: true })

    expect(screen.queryByRole('menu')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Push day' })).toHaveFocus()
  })

  it('moves through the workout menu with the arrow keys', async () => {
    const user = userEvent.setup()
    renderPage()
    await user.click(await screen.findByRole('button', { name: 'More actions for Push day' }))

    expect(screen.getByRole('menuitem', { name: 'Start' })).toHaveFocus()
    await user.keyboard('{ArrowDown}')
    expect(screen.getByRole('menuitem', { name: 'Rename' })).toHaveFocus()
    await user.keyboard('{End}')
    expect(screen.getByRole('menuitem', { name: 'Delete' })).toHaveFocus()
    await user.keyboard('{ArrowDown}')
    expect(screen.getByRole('menuitem', { name: 'Start' })).toHaveFocus()
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('menu')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'More actions for Push day' })).toHaveFocus()
  })

  it('says what a deletion removes', async () => {
    renderPage()
    await openMenu('Push day', 'Delete')

    expect(
      within(screen.getByRole('alertdialog')).getByText(
        'It is removed from your split. Your past sessions stay in History. This can’t be undone.',
      ),
    ).toBeInTheDocument()
  })

  it('does not delete the workout that is running', async () => {
    renderPage({
      status: 'active',
      sessionId: 's1',
      startedAt: Date.now(),
      workout: { id: 'w1', name: 'Push day', exercises: [] },
      exercises: [],
    })
    await openMenu('Push day', 'Delete')

    const dialog = within(screen.getByRole('alertdialog'))
    expect(
      dialog.getByText('You are doing this workout right now. Finish it first, then delete it.'),
    ).toBeInTheDocument()
    expect(dialog.getByRole('button', { name: 'Delete' })).toBeDisabled()
  })

  it('announces a rename from the page without resetting the editor of another workout', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    vi.mocked(renameWorkout).mockResolvedValue()
    const heard: string[] = []
    const listener = (event: Event) => heard.push((event as CustomEvent<string>).detail)
    window.addEventListener('gymrat:workouts-changed', listener)
    renderPage()
    await expand()
    const sets = await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.clear(sets)
    await userEvent.type(sets, '6')

    await openMenu('Pull day', 'Rename')
    const field = screen.getByRole('textbox', { name: 'Workout name' })
    await userEvent.clear(field)
    await userEvent.type(field, 'Back day{Enter}')

    await waitFor(() => expect(renameWorkout).toHaveBeenCalledWith('w2', 'Back day'))
    window.removeEventListener('gymrat:workouts-changed', listener)
    expect(heard).toEqual(['page'])
    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          expect.arrayContaining([expect.objectContaining({ exerciseId: 'e1', targetSets: 6 })]),
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
  })

  it('shows the name the coach gave when Rename is chosen', async () => {
    renderPage()
    await screen.findByText('Push day')
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([{ ...push, name: 'Upper A' }, pull]))
    act(() => announceWorkoutsChanged())
    await screen.findByText('Upper A')

    await openMenu('Upper A', 'Rename')

    expect(screen.getByRole('textbox', { name: 'Workout name' })).toHaveValue('Upper A')
  })

  it('never asks for a page below 1 after quick taps on Previous', async () => {
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([push], { page: 2, totalCount: 25 }))
    renderPage()
    await screen.findByText('Push day')

    const previous = screen.getByRole('button', { name: 'Previous' })
    fireEvent.click(previous)
    fireEvent.click(previous)

    await waitFor(() =>
      expect(getWorkoutSummaries).toHaveBeenLastCalledWith(
        expect.objectContaining({ page: 1 }),
        expect.any(AbortSignal),
      ),
    )
    const pages = vi.mocked(getWorkoutSummaries).mock.calls.map(([filter]) => filter.page ?? 1)
    expect(Math.min(...pages)).toBeGreaterThanOrEqual(1)
  })

  it('reports a failed deletion', async () => {
    vi.mocked(deleteWorkout).mockRejectedValue(new Error('boom'))
    renderPage()
    await openMenu('Push day', 'Delete')

    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }))

    expect(await screen.findByText('Could not delete the workout. Try again.')).toBeInTheDocument()
  })

  it('loads the exercises in order when a card expands and collapses again', async () => {
    renderPage()
    const toggle = await screen.findByRole('button', { name: 'Push day' })

    await userEvent.click(toggle)

    const sets = await screen.findAllByRole('spinbutton')
    expect(sets.map((input) => input.getAttribute('aria-label'))).toEqual([
      'Sets for Bench Press',
      'Minimum reps for Bench Press',
      'Maximum reps for Bench Press',
      'Sets for Barbell Row',
      'Minimum reps for Barbell Row',
      'Maximum reps for Barbell Row',
    ])
    expect(sets.map((input) => (input as HTMLInputElement).value)).toEqual(['4', '8', '12', '3', '8', '12'])

    await userEvent.click(toggle)
    await waitFor(() => expect(screen.queryByRole('spinbutton')).not.toBeInTheDocument())
  })

  it('shows an error when the workout cannot be loaded', async () => {
    vi.mocked(getWorkout).mockRejectedValue(new Error('boom'))
    renderPage()

    await expand()

    expect(await screen.findByText('Could not load this workout.')).toBeInTheDocument()
  })

  it('autosaves an edited rep range but never an inverted one', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    const minimum = await screen.findByRole('spinbutton', { name: 'Minimum reps for Bench Press' })
    const maximum = screen.getByRole('spinbutton', { name: 'Maximum reps for Bench Press' })

    await userEvent.clear(minimum)
    await userEvent.type(minimum, '14')
    await new Promise((resolve) => setTimeout(resolve, 800))

    expect(minimum).toHaveAttribute('aria-invalid', 'true')

    await userEvent.clear(minimum)
    await userEvent.type(minimum, '6')
    await userEvent.clear(maximum)
    await userEvent.type(maximum, '10')

    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          [
            { exerciseId: 'e1', targetSets: 4, repsMin: 6, repsMax: 10, rirMin: 2, rirMax: 2 },
            { exerciseId: 'e2', targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3 },
          ],
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
  })

  it('shows each target effort in the effort words and autosaves a change', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    const bench = await screen.findByRole('combobox', { name: 'Target effort for Bench Press' })

    expect(bench).toHaveDisplayValue('Good · 2 left')
    expect(screen.getByRole('combobox', { name: 'Target effort for Barbell Row' })).toHaveDisplayValue(
      'Easy–Hard · 3+ to 1 left',
    )
    expect(
      within(bench)
        .getAllByRole('option')
        .map((option) => option.textContent),
    ).toEqual([
      'Easy · 3+ left',
      'Good · 2 left',
      'Hard · 1 left',
      'Max · 0 left',
      'Easy–Good · 3+ to 2 left',
      'Easy–Hard · 3+ to 1 left',
      'Good–Hard · 2 to 1 left',
      'Easy–Max · 3+ to 0 left',
      'Good–Max · 2 to 0 left',
      'Hard–Max · 1 to 0 left',
    ])

    await userEvent.selectOptions(bench, 'Hard–Max · 1 to 0 left')

    expect(bench).toHaveDisplayValue('Hard–Max · 1 to 0 left')
    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          [
            { exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 0, rirMax: 1 },
            { exerciseId: 'e2', targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3 },
          ],
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
  })

  it('adds, edits, removes and saves exercises', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')

    await userEvent.type(screen.getByRole('textbox', { name: 'Search exercises' }), 'sq')
    expect(await screen.findByRole('button', { name: 'Already added Bench Press' })).toBeDisabled()
    await userEvent.click(screen.getByRole('button', { name: 'Add Squat' }))
    expect(screen.getByRole('textbox', { name: 'Search exercises' })).toHaveValue('')

    const squatSets = screen.getByRole('spinbutton', { name: 'Sets for Squat' })
    expect(squatSets).toHaveValue(3)
    await userEvent.clear(squatSets)
    await userEvent.type(squatSets, '5')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          [
            { exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 },
            { exerciseId: 'e3', targetSets: 5, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3 },
          ],
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
    expect(await screen.findByText('Saved')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument()
  })

  it('brings a removed exercise back at its old place with its weight step', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Bench Press' }))
    const rowEntry = { exerciseId: 'e2', targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3 }
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenLastCalledWith('w1', [rowEntry], expect.any(Array)), {
      timeout: 3000,
    })

    expect(screen.getByText('Removed Bench Press')).toBeInTheDocument()
    await expectNoA11yViolations()
    await userEvent.click(screen.getByRole('button', { name: 'Undo' }))

    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          [
            { exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2, weightStepKg: 2.5 },
            rowEntry,
          ],
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
    expect(screen.queryByRole('button', { name: 'Undo' })).not.toBeInTheDocument()
    expect(await screen.findByText('Saved')).toBeInTheDocument()

    const sets = screen.getByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.clear(sets)
    await userEvent.type(sets, '5')

    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          [{ exerciseId: 'e1', targetSets: 5, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 }, rowEntry],
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
  })

  it('sends the order it last stored with every save', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')

    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1), { timeout: 3000 })
    expect(vi.mocked(replaceWorkoutExercises).mock.lastCall?.[2]).toEqual(['e1', 'e2'])

    await userEvent.click(screen.getByRole('button', { name: 'Undo' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(2), { timeout: 3000 })
    expect(vi.mocked(replaceWorkoutExercises).mock.lastCall?.[2]).toEqual(['e1'])
  })

  it('says so and loads the workout again when it was changed on another device', async () => {
    vi.mocked(replaceWorkoutExercises).mockRejectedValueOnce(
      new ApiError(409, 'changed', 'BLException_WorkoutsService_WorkoutChanged'),
    )
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    vi.mocked(getWorkout).mockResolvedValue({
      id: 'w1',
      name: 'Push day',
      exercises: [
        { order: 1, targetSets: 5, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2, weightStepKg: 2.5, exercise: squat },
      ],
    })

    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    expect(
      await screen.findByText(
        'This workout was changed on another device. Your changes since the last save were not kept.',
        {},
        { timeout: 3000 },
      ),
    ).toBeInTheDocument()
    expect(await screen.findByRole('spinbutton', { name: 'Sets for Squat' })).toHaveValue(5)
    expect(screen.queryByRole('button', { name: 'Undo' })).not.toBeInTheDocument()
    expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1)
  })

  it('undoes two removals one after the other and keeps the order', async () => {
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Bench Press' }))
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    expect(screen.getByText('Removed Barbell Row')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Undo' }))
    expect(screen.getByText('Removed Bench Press')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Undo' }))

    const names = screen.getAllByRole('button', { name: /^Remove / }).map((button) => button.getAttribute('aria-label'))
    expect(names).toEqual(['Remove Bench Press', 'Remove Barbell Row'])
    expect(screen.queryByRole('button', { name: 'Undo' })).not.toBeInTheDocument()
  })

  it('puts a removed exercise back after the one that stood before it', async () => {
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await userEvent.type(screen.getByRole('textbox', { name: 'Search exercises' }), 'sq')
    await userEvent.click(await screen.findByRole('button', { name: 'Add Squat' }))
    fireEvent.keyDown(screen.getByRole('button', { name: /Reorder Squat/ }), { key: 'ArrowUp' })
    await userEvent.click(screen.getByRole('button', { name: 'Undo' }))

    const names = screen.getAllByRole('button', { name: /^Remove / }).map((button) => button.getAttribute('aria-label'))
    expect(names).toEqual(['Remove Squat', 'Remove Bench Press', 'Remove Barbell Row'])
  })

  it('moves the focus to Undo after a removal with the keyboard and back to the exercise', async () => {
    const user = userEvent.setup()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    screen.getByRole('button', { name: 'Remove Bench Press' }).focus()
    await user.keyboard('{Enter}')

    expect(screen.getByRole('button', { name: 'Undo' })).toHaveFocus()
    await user.keyboard('{Enter}')

    expect(screen.getByRole('button', { name: 'Remove Bench Press' })).toHaveFocus()
  })

  it('sends nothing when a removal is undone before it is saved', async () => {
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Bench Press' }))
    await userEvent.click(screen.getByRole('button', { name: 'Undo' }))
    await new Promise((resolve) => setTimeout(resolve, 900))

    expect(screen.getByRole('spinbutton', { name: 'Sets for Bench Press' })).toHaveValue(4)
    expect(replaceWorkoutExercises).not.toHaveBeenCalled()
  })

  it('does not save while a set count is out of range', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    const [first] = await screen.findAllByRole('spinbutton')

    await userEvent.clear(first)
    await userEvent.type(first, '21')
    await new Promise((resolve) => setTimeout(resolve, 900))
  })

  it('reloads an open editor when the coach changes workouts and drops the unsaved edit', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    vi.mocked(getWorkout).mockResolvedValue({
      id: 'w1',
      name: 'Push day',
      exercises: [
        { order: 1, targetSets: 5, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2, weightStepKg: 2.5, exercise: squat },
      ],
    })

    act(() => announceWorkoutsChanged())

    expect(await screen.findByRole('spinbutton', { name: 'Sets for Squat' })).toHaveValue(5)
    await new Promise((resolve) => setTimeout(resolve, 800))
  })

  it('sends the next save only after the one before it has finished', async () => {
    let finishFirst!: () => void
    vi.mocked(replaceWorkoutExercises)
      .mockReturnValueOnce(
        new Promise<void>((resolve) => {
          finishFirst = resolve
        }),
      )
      .mockResolvedValue()
    renderPage()
    await expand()
    const sets = await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1), { timeout: 3000 })

    await userEvent.clear(sets)
    await userEvent.type(sets, '5')
    await new Promise((resolve) => setTimeout(resolve, 800))

    expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1)
    await act(async () => finishFirst())
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(2))
    expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
      'w1',
      [{ exerciseId: 'e1', targetSets: 5, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 }],
      expect.any(Array),
    )
    expect(await screen.findByText('Saved')).toBeInTheDocument()
  })

  it('does not send a queued save after the coach changes workouts', async () => {
    let finishFirst!: () => void
    vi.mocked(replaceWorkoutExercises)
      .mockReturnValueOnce(
        new Promise<void>((resolve) => {
          finishFirst = resolve
        }),
      )
      .mockResolvedValue()
    renderPage()
    await expand()
    const sets = await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1), { timeout: 3000 })
    await userEvent.clear(sets)
    await userEvent.type(sets, '5')
    await new Promise((resolve) => setTimeout(resolve, 800))

    act(() => announceWorkoutsChanged())
    await act(async () => finishFirst())

    await waitFor(() => expect(getWorkout).toHaveBeenCalledTimes(2))
    expect(await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })).toBeInTheDocument()
    expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1)
  })

  it('loads a reopened editor only after the save made on closing it', async () => {
    let finishFirst!: () => void
    vi.mocked(replaceWorkoutExercises)
      .mockReturnValueOnce(
        new Promise<void>((resolve) => {
          finishFirst = resolve
        }),
      )
      .mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1), { timeout: 3000 })
    await expand()
    await waitFor(() => expect(screen.queryByRole('spinbutton')).not.toBeInTheDocument())

    await expand()

    expect(await screen.findByText('Loading workout…')).toBeInTheDocument()
    expect(getWorkout).toHaveBeenCalledTimes(1)
    await act(async () => finishFirst())
    await waitFor(() => expect(getWorkout).toHaveBeenCalledTimes(2))
  })

  it('reports a failed save', async () => {
    vi.mocked(replaceWorkoutExercises).mockRejectedValue(new Error('boom'))
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')

    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    expect(await screen.findByText('Could not save', undefined, { timeout: 3000 })).toBeInTheDocument()
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByText('Saved')).toBeInTheDocument()
  })

  it('saves pending edits when the editor closes', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    await expand()

    await waitFor(() =>
      expect(replaceWorkoutExercises).toHaveBeenCalledWith(
        'w1',
        [{ exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 }],
        expect.any(Array),
      ),
    )
  })

  it('reorders with the keyboard', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')

    const handle = screen.getByRole('button', { name: /Reorder Bench Press/ })
    fireEvent.pointerDown(handle)
    fireEvent.keyDown(handle, { key: 'Enter' })
    fireEvent.keyDown(handle, { key: 'ArrowUp' })
    fireEvent.keyDown(handle, { key: 'ArrowDown' })
    fireEvent.keyDown(screen.getByRole('button', { name: /Reorder Barbell Row/ }), { key: 'ArrowUp' })
    fireEvent.keyDown(screen.getByRole('button', { name: /Reorder Bench Press/ }), { key: 'ArrowUp' })
    fireEvent.keyDown(screen.getByRole('button', { name: /Reorder Bench Press/ }), { key: 'ArrowDown' })

    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          [
            { exerciseId: 'e2', targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3 },
            { exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 },
          ],
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
  })

  it('shows an empty list message and exercise search states', async () => {
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w1', name: 'Push day', exercises: [] })
    renderPage()
    await expand()
    expect(await screen.findByText('You haven’t added any exercises yet.')).toBeInTheDocument()
    const search = screen.getByRole('textbox', { name: 'Search exercises' })

    vi.mocked(searchExercises).mockResolvedValue({ items: [], page: 1, pageSize: 20, totalCount: 0 })
    await userEvent.type(search, 'zz')
    expect(await screen.findByText('No exercises match “zz”.')).toBeInTheDocument()

    vi.mocked(searchExercises).mockRejectedValue(new Error('boom'))
    await userEvent.type(search, 'x')
    expect(await screen.findByText('Could not load exercises.')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Clear search' }))
    expect(search).toHaveValue('')
    vi.mocked(searchExercises).mockResolvedValue({ items: [bench, row, squat], page: 1, pageSize: 20, totalCount: 3 })
    await userEvent.type(search, 'sq')
    expect(await screen.findByRole('button', { name: 'Add Squat' })).toBeInTheDocument()
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Add Squat' })).not.toBeInTheDocument())
    await userEvent.type(search, 'a')
    expect(await screen.findByRole('button', { name: 'Add Squat' })).toBeInTheDocument()
    await userEvent.click(document.body)
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Add Squat' })).not.toBeInTheDocument())
  })

  it('shows the exercises of a searched muscle first and says when the list is cut', async () => {
    const triceps = { ...bench, id: 'e4', name: 'Skull Crusher', mainMuscle: 'Triceps' as const, secondaryMuscles: [] }
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w1', name: 'Push day', exercises: [] })
    vi.mocked(searchExercises).mockResolvedValue({
      items: [bench, row, triceps],
      page: 1,
      pageSize: 100,
      totalCount: 130,
    })
    renderPage()
    await expand()

    await userEvent.type(await screen.findByRole('textbox', { name: 'Search exercises' }), 'triceps')

    const groups = await screen.findAllByText(/^(Chest|Back|Triceps)$/, { selector: '.exercise-picker__group' })
    expect(groups.map((group) => group.textContent)).toEqual(['Triceps', 'Chest', 'Back'])
    expect(searchExercises).toHaveBeenLastCalledWith(expect.objectContaining({ pageSize: 100 }), expect.anything())
    expect(screen.getByText('Showing 3 of 130. Keep typing to narrow it down.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Create custom exercise' })).toBeInTheDocument()
  })

  it('does not say the list was cut when everything is shown', async () => {
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w1', name: 'Push day', exercises: [] })
    renderPage()
    await expand()

    await userEvent.type(await screen.findByRole('textbox', { name: 'Search exercises' }), 'b')

    expect(await screen.findByRole('button', { name: 'Add Bench Press' })).toBeInTheDocument()
    expect(screen.queryByText(/Keep typing to narrow it down/)).not.toBeInTheDocument()
  })

  it('says that it is not saving and keeps the other edits when one field is empty', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    const view = renderPage()
    await expand()
    const sets = await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.clear(sets)
    await userEvent.type(sets, '5')
    await screen.findByText('Saved', undefined, { timeout: 3000 })

    await userEvent.clear(sets)
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    expect(await screen.findByText(/Not saved/)).toBeInTheDocument()
    view.unmount()

    await waitFor(() =>
      expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
        'w1',
        [{ exerciseId: 'e1', targetSets: 5, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 }],
        expect.any(Array),
      ),
    )
  })

  it('saves the other edits while a field is invalid and does not fall back to a half-typed value', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    const sets = await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.clear(sets)
    await userEvent.type(sets, '25')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    await waitFor(
      () =>
        expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
          'w1',
          [{ exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 }],
          expect.any(Array),
        ),
      { timeout: 3000 },
    )
  })

  it('does not leave Saving on screen when a field becomes invalid during a save', async () => {
    let finish: () => void = () => undefined
    vi.mocked(replaceWorkoutExercises).mockReturnValue(new Promise<void>((resolve) => (finish = resolve)))
    renderPage()
    await expand()
    const sets = await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.clear(sets)
    await userEvent.type(sets, '5')
    await screen.findByText('Saving…', undefined, { timeout: 3000 })

    await userEvent.clear(sets)
    expect(screen.getByText(/Not saved/)).toBeInTheDocument()
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    await act(async () => finish())
    expect(screen.getByText(/Not saved/)).toBeInTheDocument()

    await userEvent.type(sets, '2')
    expect(await screen.findByText('Saved', undefined, { timeout: 3000 })).toBeInTheDocument()
  })

  it('sends a change that is undone while its save is running', async () => {
    let finish: () => void = () => undefined
    vi.mocked(replaceWorkoutExercises).mockReturnValueOnce(new Promise<void>((resolve) => (finish = resolve)))
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    const sets = await screen.findByRole('spinbutton', { name: 'Sets for Bench Press' })
    await userEvent.clear(sets)
    await userEvent.type(sets, '5')
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1), { timeout: 3000 })

    await userEvent.clear(sets)
    await userEvent.type(sets, '4')
    await act(async () => finish())

    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(2), { timeout: 3000 })
    expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
      'w1',
      [
        { exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 },
        { exerciseId: 'e2', targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3 },
      ],
      expect.any(Array),
    )
  })

  it('shows an error when the save made on closing the editor fails', async () => {
    vi.mocked(replaceWorkoutExercises).mockRejectedValue(new Error('boom'))
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await expand()

    expect(await screen.findByText('Could not save your last changes to the workout.')).toBeInTheDocument()
  })

  it('says so when the save made on closing the editor is refused', async () => {
    vi.mocked(replaceWorkoutExercises).mockRejectedValue(
      new ApiError(409, 'changed', 'BLException_WorkoutsService_WorkoutChanged'),
    )
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await expand()

    expect(
      await screen.findByText(
        'This workout was changed on another device. Your changes since the last save were not kept.',
      ),
    ).toBeInTheDocument()
    expect(screen.queryByText('Could not save your last changes to the workout.')).not.toBeInTheDocument()
    expect(getWorkout).toHaveBeenCalledTimes(1)
  })

  it('sends the same save again when the answer was lost', async () => {
    vi.mocked(replaceWorkoutExercises).mockRejectedValueOnce(new ApiError(0, 'down')).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }, { timeout: 3000 }))

    expect(await screen.findByText('Saved')).toBeInTheDocument()
    const [first, second] = vi.mocked(replaceWorkoutExercises).mock.calls
    expect(first[2]).toEqual(['e1', 'e2'])
    expect(second).toEqual(first)

    await userEvent.click(screen.getByRole('button', { name: 'Undo' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(3), { timeout: 3000 })
    expect(vi.mocked(replaceWorkoutExercises).mock.lastCall?.[2]).toEqual(['e1'])
  })

  it('shows an error when a save that was running when the editor closed fails', async () => {
    let fail: (error: Error) => void = () => undefined
    vi.mocked(replaceWorkoutExercises).mockReturnValue(new Promise<void>((_, reject) => (fail = reject)))
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1), { timeout: 3000 })
    await expand()

    await act(async () => fail(new Error('boom')))

    expect(await screen.findByText('Could not save your last changes to the workout.')).toBeInTheDocument()
  })

  it('does not report a save error for a workout that was just deleted', async () => {
    vi.mocked(replaceWorkoutExercises).mockRejectedValue(new Error('not found'))
    vi.mocked(deleteWorkout).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    vi.mocked(getWorkoutSummaries).mockResolvedValue(page([pull]))

    await userEvent.click(screen.getByRole('button', { name: 'More actions for Push day' }))
    await userEvent.click(screen.getByRole('menuitem', { name: 'Delete' }))
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }))

    await waitFor(() => expect(screen.queryByText('Push day')).not.toBeInTheDocument())
    expect(screen.queryByText('Could not save your last changes to the workout.')).not.toBeInTheDocument()
  })

  it('offers Start in the menu of a workout with exercises', async () => {
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'More actions for Push day' }))

    expect(screen.getByRole('menuitem', { name: 'Start' })).toBeInTheDocument()
  })

  it('hides Start while another workout is running', async () => {
    renderPage({
      status: 'active',
      sessionId: 's1',
      startedAt: Date.now(),
      workout: { id: 'w2', name: 'Pull day', exercises: [] },
      exercises: [],
    })
    await userEvent.click(await screen.findByRole('button', { name: 'More actions for Push day' }))

    expect(screen.getByRole('menuitem', { name: 'Rename' })).toBeInTheDocument()
    expect(screen.queryByRole('menuitem', { name: 'Start' })).not.toBeInTheDocument()
  })

  it('still saves a pending edit when deleting the workout fails', async () => {
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    vi.mocked(deleteWorkout).mockRejectedValue(new Error('boom'))
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    await userEvent.click(screen.getByRole('button', { name: 'More actions for Push day' }))
    await userEvent.click(screen.getByRole('menuitem', { name: 'Delete' }))
    await userEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete' }))
    expect(await screen.findByText('Could not delete the workout. Try again.')).toBeInTheDocument()
    await expand()

    await waitFor(() =>
      expect(replaceWorkoutExercises).toHaveBeenLastCalledWith(
        'w1',
        [{ exerciseId: 'e1', targetSets: 4, repsMin: 8, repsMax: 12, rirMin: 2, rirMax: 2 }],
        expect.any(Array),
      ),
    )
    expect(screen.queryByText('Could not save your last changes to the workout.')).not.toBeInTheDocument()
  })

  it('does not ask before the tab closes after the coach discarded a failed edit', async () => {
    vi.mocked(replaceWorkoutExercises).mockRejectedValue(new Error('boom'))
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await screen.findByText('Could not save', undefined, { timeout: 3000 })

    act(() => announceWorkoutsChanged())
    await screen.findAllByRole('spinbutton')

    const event = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(event)
    expect(event.defaultPrevented).toBe(false)
  })

  it('does not show a false error when a failed save is followed by a good one on closing', async () => {
    let fail: (error: Error) => void = () => undefined
    vi.mocked(replaceWorkoutExercises).mockReturnValueOnce(new Promise<void>((_, reject) => (fail = reject)))
    vi.mocked(replaceWorkoutExercises).mockResolvedValue()
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(1), { timeout: 3000 })
    await userEvent.click(screen.getByRole('button', { name: 'Remove Bench Press' }))
    await expand()

    await act(async () => fail(new Error('boom')))
    await waitFor(() => expect(replaceWorkoutExercises).toHaveBeenCalledTimes(2))

    expect(screen.queryByText('Could not save your last changes to the workout.')).not.toBeInTheDocument()
  })

  it('asks before the tab closes while an edit is waiting to be saved', async () => {
    renderPage()
    await expand()
    await screen.findAllByRole('spinbutton')
    await userEvent.click(screen.getByRole('button', { name: 'Remove Barbell Row' }))

    const event = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(event)

    expect(event.defaultPrevented).toBe(true)
  })

  it('ignores a search answer for an older term that arrives late', async () => {
    let answerOld: (page: Awaited<ReturnType<typeof searchExercises>>) => void = () => undefined
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w1', name: 'Push day', exercises: [] })
    vi.mocked(searchExercises).mockReturnValueOnce(new Promise((resolve) => (answerOld = resolve)))
    vi.mocked(searchExercises).mockResolvedValue({ items: [squat], page: 1, pageSize: 100, totalCount: 1 })
    renderPage()
    await expand()
    const search = await screen.findByRole('textbox', { name: 'Search exercises' })

    await userEvent.type(search, 'b')
    await userEvent.type(search, 's')
    expect(await screen.findByRole('button', { name: 'Add Squat' })).toBeInTheDocument()
    await act(async () => answerOld({ items: [bench], page: 1, pageSize: 100, totalCount: 1 }))

    expect(screen.queryByRole('button', { name: 'Add Bench Press' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add Squat' })).toBeInTheDocument()
  })

  it('stops adding at 50 exercises and says why', async () => {
    const many = Array.from({ length: 50 }, (_, index) => ({
      order: index + 1,
      targetSets: 3,
      repsMin: 8,
      repsMax: 12,
      rirMin: 2,
      rirMax: 2,
      weightStepKg: 2.5,
      exercise: { ...bench, id: 'x' + index, name: 'Exercise ' + index },
    }))
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w1', name: 'Push day', exercises: many })
    renderPage()
    await expand()

    expect(await screen.findByRole('textbox', { name: 'Search exercises' })).toBeDisabled()
    expect(screen.getByText('A workout can have up to 50 exercises.')).toBeInTheDocument()
  })

  it('has no accessibility violations', async () => {
    renderPage()
    await screen.findByText('Push day')

    await expectNoA11yViolations()
  })

  it('creates and adds a custom exercise after the latest search returns no matches', async () => {
    vi.mocked(getWorkout).mockResolvedValue({ id: 'w1', name: 'Push day', exercises: [] })
    vi.mocked(searchExercises).mockResolvedValue({ items: [], page: 1, pageSize: 20, totalCount: 0 })
    const custom = { ...row, id: 'custom', name: 'Low cable row', equipment: 'Cable' as const, isCustom: true }
    vi.mocked(createCustomExercise).mockResolvedValue(custom)
    renderPage()
    await expand()

    await userEvent.type(await screen.findByRole('textbox', { name: 'Search exercises' }), custom.name)
    await userEvent.click(await screen.findByRole('button', { name: 'Create custom exercise' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Create custom exercise' }))
    expect(dialog.getByRole('textbox', { name: 'Name' })).toHaveValue(custom.name)
    await userEvent.selectOptions(dialog.getByRole('combobox', { name: 'Main muscle' }), 'Back')
    await userEvent.selectOptions(dialog.getByRole('combobox', { name: 'Equipment' }), 'Cable')
    await userEvent.click(dialog.getByRole('button', { name: 'Create and add' }))

    expect(await screen.findByRole('spinbutton', { name: `Sets for ${custom.name}` })).toHaveValue(3)
    await waitFor(() =>
      expect(replaceWorkoutExercises).toHaveBeenCalledWith(
        'w1',
        [{ exerciseId: custom.id, targetSets: 3, repsMin: 8, repsMax: 12, rirMin: 1, rirMax: 3 }],
        expect.any(Array),
      ),
    )
  })
})
