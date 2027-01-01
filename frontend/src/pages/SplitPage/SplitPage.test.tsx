import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { assignSplitDay, getSplit } from '../../api/split'
import { getWorkoutSummaries, type WorkoutSummary } from '../../api/workouts'
import { ToastProvider } from '../../components/ui/Toast'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'
import { SplitPage } from './SplitPage'
import { expectNoA11yViolations } from '../../test/a11y'

vi.mock('../../api/split')
vi.mock('../../api/workouts')

const push: WorkoutSummary = {
  id: 'w1',
  name: 'Push day',
  exerciseCount: 6,
  mainMuscles: ['Chest', 'Triceps', 'Chest'],
}
const legs: WorkoutSummary = { id: 'w2', name: 'Leg day', exerciseCount: 5, mainMuscles: ['Quads'] }
const everything: WorkoutSummary = {
  id: 'w3',
  name: 'Everything',
  exerciseCount: 9,
  mainMuscles: ['Chest', 'Back', 'Quads', 'Hamstrings', 'Shoulders', 'Biceps'],
}

function days(assigned: Record<number, WorkoutSummary> = {}) {
  return [1, 2, 3, 4, 5, 6, 7].map((day) => ({ day, workout: assigned[day] ?? null }))
}

function renderPage() {
  return render(
    <MemoryRouter>
      <ToastProvider>
        <SplitPage />
      </ToastProvider>
    </MemoryRouter>,
  )
}

const scrollIntoView = vi.fn()

describe('SplitPage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
    Element.prototype.scrollIntoView = scrollIntoView
  })

  beforeEach(() => {
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push }))
    vi.mocked(getWorkoutSummaries).mockResolvedValue({
      items: [push, legs, everything],
      page: 1,
      pageSize: 100,
      totalCount: 3,
    })
    vi.mocked(assignSplitDay).mockResolvedValue(undefined)
  })

  afterEach(() => {
    vi.resetAllMocks()
    vi.useRealTimers()
  })

  it('shows seven days with the assigned workout and unique muscles', async () => {
    renderPage()

    const monday = await screen.findByRole('listitem', { name: 'Monday' })
    expect(within(monday).getByRole('button', { name: 'Monday workout' })).toHaveTextContent('Push day')
    expect(within(monday).getAllByText('Chest')).toHaveLength(1)
    expect(within(monday).getByText('Triceps')).toBeInTheDocument()
    expect(screen.getAllByRole('listitem').filter((item) => item.classList.contains('day-card'))).toHaveLength(7)
    expect(
      within(screen.getByRole('listitem', { name: 'Tuesday' })).getByRole('button', { name: 'Tuesday workout' }),
    ).toHaveTextContent('Rest day')
  })

  it.each([
    [new Date(2026, 10, 1), 'Sunday'],
    [new Date(2026, 10, 2), 'Monday'],
  ])('highlights today on %s', async (date, name) => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(date)
    renderPage()

    const card = await screen.findByRole('listitem', { name })
    expect(within(card).getByText('Today')).toBeInTheDocument()
    expect(screen.getAllByText('Today')).toHaveLength(1)
    await waitFor(() => expect(scrollIntoView).toHaveBeenCalled())
  })

  it('shows a full body chip from six muscle groups', async () => {
    vi.mocked(getSplit).mockResolvedValue(days({ 5: everything }))
    renderPage()

    const friday = await screen.findByRole('listitem', { name: 'Friday' })
    expect(within(friday).getByText('Full body')).toBeInTheDocument()
    expect(within(friday).queryByText('Chest')).not.toBeInTheDocument()
  })

  it('reloads the split when the coach changes workouts', async () => {
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    vi.mocked(getSplit).mockResolvedValue(days({ 2: legs }))

    act(() => announceWorkoutsChanged())

    const tuesday = await screen.findByRole('listitem', { name: 'Tuesday' })
    await waitFor(() =>
      expect(within(tuesday).getByRole('button', { name: 'Tuesday workout' })).toHaveTextContent('Leg day'),
    )
    expect(getSplit).toHaveBeenCalledTimes(2)
  })

  it('keeps choices that are not saved yet when the coach changes workouts', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push, 2: legs }))

    act(() => announceWorkoutsChanged())

    await waitFor(() => expect(getSplit).toHaveBeenCalledTimes(2))
    await waitFor(() =>
      expect(
        within(screen.getByRole('listitem', { name: 'Tuesday' })).getByRole('button', { name: 'Tuesday workout' }),
      ).toHaveTextContent('Leg day'),
    )
    expect(
      within(screen.getByRole('listitem', { name: 'Friday' })).getByRole('button', { name: 'Friday workout' }),
    ).toHaveTextContent('Leg day')
    expect(screen.getByRole('button', { name: 'Save split' })).toBeEnabled()
  })

  it('shows what the coach stored after a save and a later coach change', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    await user.click(screen.getByRole('button', { name: 'Save split' }))
    await waitFor(() => expect(assignSplitDay).toHaveBeenCalledWith(5, 'w2'))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save split' })).toBeDisabled())
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push, 5: everything }))

    act(() => announceWorkoutsChanged())

    await waitFor(() =>
      expect(
        within(screen.getByRole('listitem', { name: 'Friday' })).getByRole('button', { name: 'Friday workout' }),
      ).toHaveTextContent('Everything'),
    )
    expect(screen.getByRole('button', { name: 'Save split' })).toBeDisabled()
  })

  it('keeps the data of a reload that finishes while a save is running', async () => {
    const user = userEvent.setup()
    let finish: () => void = () => undefined
    vi.mocked(assignSplitDay).mockReturnValue(new Promise<void>((resolve) => (finish = resolve)))
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    await user.click(screen.getByRole('button', { name: 'Save split' }))
    await waitFor(() => expect(assignSplitDay).toHaveBeenCalled())
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push, 2: everything, 5: legs }))

    act(() => announceWorkoutsChanged())
    await waitFor(() =>
      expect(
        within(screen.getByRole('listitem', { name: 'Tuesday' })).getByRole('button', { name: 'Tuesday workout' }),
      ).toHaveTextContent('Everything'),
    )
    await act(async () => finish())

    expect(
      within(screen.getByRole('listitem', { name: 'Tuesday' })).getByRole('button', { name: 'Tuesday workout' }),
    ).toHaveTextContent('Everything')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save split' })).toBeDisabled())
  })

  it('keeps the user’s choice and says so when the coach changed the same day', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push, 5: everything }))

    act(() => announceWorkoutsChanged())

    expect(
      await screen.findByText('The coach changed Friday to Everything. Your choice is kept until you save.'),
    ).toBeInTheDocument()
    expect(
      within(screen.getByRole('listitem', { name: 'Friday' })).getByRole('button', { name: 'Friday workout' }),
    ).toHaveTextContent('Leg day')
  })

  it('keeps the same-day note through another reload until the user saves', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push, 5: everything }))
    act(() => announceWorkoutsChanged())
    const note = 'The coach changed Friday to Everything. Your choice is kept until you save.'
    expect(await screen.findByText(note)).toBeInTheDocument()

    act(() => announceWorkoutsChanged())
    await waitFor(() => expect(getSplit).toHaveBeenCalledTimes(3))
    expect(screen.getByText(note)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Save split' }))
    await waitFor(() => expect(screen.queryByText(note)).not.toBeInTheDocument())
  })

  it('says so when the workout of a chosen day was deleted', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [push], page: 1, pageSize: 100, totalCount: 1 })

    act(() => announceWorkoutsChanged())

    expect(
      await screen.findByText('The workout you chose for Friday was deleted. The day shows what is stored.'),
    ).toBeInTheDocument()
  })

  it('does not show a reverted split when a reload that started before a save ends after it', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    let answer: (value: ReturnType<typeof days>) => void = () => undefined
    vi.mocked(getSplit).mockReturnValueOnce(new Promise((resolve) => (answer = resolve)))
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push, 5: legs }))
    act(() => announceWorkoutsChanged())
    await waitFor(() => expect(getSplit).toHaveBeenCalledTimes(2))
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    await user.click(screen.getByRole('button', { name: 'Save split' }))
    await waitFor(() => expect(assignSplitDay).toHaveBeenCalledWith(5, 'w2'))

    await act(async () => answer(days({ 1: push })))

    await waitFor(() => expect(screen.getByRole('button', { name: 'Save split' })).toBeDisabled())
    expect(
      within(screen.getByRole('listitem', { name: 'Friday' })).getByRole('button', { name: 'Friday workout' }),
    ).toHaveTextContent('Leg day')
  })

  it('drops a choice whose workout no longer exists after a change', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    await user.click(screen.getByRole('button', { name: 'Friday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [push], page: 1, pageSize: 100, totalCount: 1 })

    act(() => announceWorkoutsChanged())

    await waitFor(() =>
      expect(
        within(screen.getByRole('listitem', { name: 'Friday' })).getByRole('button', { name: 'Friday workout' }),
      ).toHaveTextContent('Rest day'),
    )
  })

  it('keeps the loaded page when a reload in the background fails', async () => {
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    vi.mocked(getSplit).mockRejectedValue(new Error('boom'))

    act(() => announceWorkoutsChanged())

    await waitFor(() => expect(getSplit).toHaveBeenCalledTimes(2))
    expect(screen.queryByText('Could not load your split')).not.toBeInTheDocument()
    expect(screen.getByRole('listitem', { name: 'Monday' })).toBeInTheDocument()
  })

  it('saves only the changed days', async () => {
    const user = userEvent.setup()
    renderPage()
    const save = await screen.findByRole('button', { name: 'Save split' })
    expect(save).toBeDisabled()

    await user.click(screen.getByRole('button', { name: 'Monday workout' }))
    await user.click(screen.getByRole('option', { name: 'Rest day' }))
    await user.click(screen.getByRole('button', { name: 'Wednesday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    expect(within(screen.getByRole('listitem', { name: 'Wednesday' })).getByText('Quads')).toBeInTheDocument()
    await user.click(save)

    expect(await screen.findByText('Split saved')).toBeInTheDocument()
    expect(assignSplitDay).toHaveBeenCalledTimes(2)
    expect(assignSplitDay).toHaveBeenCalledWith(1, null)
    expect(assignSplitDay).toHaveBeenCalledWith(3, 'w2')
    expect(save).toBeDisabled()
  })

  it('reports a failed save', async () => {
    vi.mocked(assignSplitDay).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Tuesday workout' }))
    await user.click(screen.getByRole('option', { name: 'Push day' }))
    await user.click(screen.getByRole('button', { name: 'Save split' }))

    expect(await screen.findByText('Could not save your split. Try again.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Save split' })).toBeEnabled()
  })

  it('closes the menu on escape and outside click, and supports keyboard choice', async () => {
    const user = userEvent.setup()
    renderPage()
    const trigger = await screen.findByRole('button', { name: 'Tuesday workout' })

    await user.click(trigger)
    expect(screen.getByRole('listbox')).toBeInTheDocument()
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()

    await user.click(trigger)
    await user.click(document.body)
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()

    await user.click(trigger)
    screen.getByRole('option', { name: 'Leg day' }).focus()
    await user.keyboard('{Enter}')
    expect(trigger).toHaveTextContent('Leg day')

    await user.click(trigger)
    screen.getByRole('option', { name: 'Rest day' }).focus()
    await user.keyboard('{Enter}')
    expect(trigger).toHaveTextContent('Rest day')

    await user.click(trigger)
    screen.getByRole('option', { name: 'Leg day' }).focus()
    await user.keyboard('a')
    expect(screen.getByRole('listbox')).toBeInTheDocument()
  })

  it('navigates the menu with arrows, home, end and space', async () => {
    const user = userEvent.setup()
    renderPage()
    const trigger = await screen.findByRole('button', { name: 'Tuesday workout' })

    trigger.focus()
    await user.keyboard('{ArrowDown}')
    expect(screen.getByRole('listbox')).toBeInTheDocument()
    await user.keyboard('{ArrowDown}')
    expect(screen.getByRole('option', { name: 'Rest day' })).toHaveFocus()
    await user.keyboard('{ArrowDown}{ArrowDown}')
    expect(screen.getByRole('option', { name: 'Leg day' })).toHaveFocus()
    await user.keyboard('{End}')
    expect(screen.getByRole('option', { name: 'Everything' })).toHaveFocus()
    await user.keyboard('{ArrowDown}')
    expect(screen.getByRole('option', { name: 'Everything' })).toHaveFocus()
    await user.keyboard('{Home}')
    expect(screen.getByRole('option', { name: 'Rest day' })).toHaveFocus()
    await user.keyboard('{ArrowDown}{ }')

    expect(trigger).toHaveTextContent('Push day')
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()

    await user.click(trigger)
    await user.keyboard('{ArrowUp}')
    expect(screen.getByRole('option', { name: 'Everything' })).toHaveFocus()
    await user.keyboard('{Escape}')
    expect(trigger).toHaveFocus()
  })

  it('retries after a load failure', async () => {
    vi.mocked(getSplit).mockRejectedValueOnce(new Error('down'))
    const user = userEvent.setup()
    renderPage()

    expect(await screen.findByText('Could not load your split')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Try again' }))

    await waitFor(() => expect(screen.getByRole('listitem', { name: 'Monday' })).toBeInTheDocument())
  })

  it('has no accessibility violations', async () => {
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })

    await expectNoA11yViolations()
  })
})
