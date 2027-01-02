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

  it('waits for a running save before it reloads after a coach change', async () => {
    const user = userEvent.setup()
    let finish: () => void = () => undefined
    vi.mocked(assignSplitDay).mockReturnValueOnce(new Promise<void>((resolve) => (finish = resolve)))
    renderPage()
    await user.click(await screen.findByRole('button', { name: 'Tuesday workout' }))
    await user.click(screen.getByRole('option', { name: 'Push day' }))

    act(() => announceWorkoutsChanged())
    expect(getSplit).toHaveBeenCalledTimes(1)
    vi.mocked(getSplit).mockResolvedValue(days({ 1: push, 2: push }))
    finish()

    await waitFor(() => expect(getSplit).toHaveBeenCalledTimes(2))
    expect(screen.getByRole('button', { name: 'Tuesday workout' })).toHaveTextContent('Push day')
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

  it('saves a day as soon as it is chosen', async () => {
    const user = userEvent.setup()
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })
    expect(screen.queryByRole('button', { name: 'Save split' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Monday workout' }))
    await user.click(screen.getByRole('option', { name: 'Rest day' }))
    await user.click(screen.getByRole('button', { name: 'Wednesday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))

    await waitFor(() => expect(document.querySelector('.split-page__status')).toHaveTextContent('Saved'))
    expect(assignSplitDay).toHaveBeenCalledTimes(2)
    expect(assignSplitDay).toHaveBeenCalledWith(1, null)
    expect(assignSplitDay).toHaveBeenCalledWith(3, 'w2')
    expect(within(screen.getByRole('listitem', { name: 'Wednesday' })).getByText('Quads')).toBeInTheDocument()
  })

  it('goes back to the stored workout and says so when a save fails', async () => {
    vi.mocked(assignSplitDay).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Tuesday workout' }))
    await user.click(screen.getByRole('option', { name: 'Push day' }))

    expect(await screen.findByText('Could not save Tuesday. Your last change was undone.')).toBeInTheDocument()
    expect(document.querySelector('.split-page__status')).toHaveTextContent('Could not save')
    expect(screen.getByRole('button', { name: 'Tuesday workout' })).not.toHaveTextContent('Push day')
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
    await waitFor(() => expect(document.querySelector('.split-page__status')).toHaveTextContent('Saved'))

    await act(async () => answer(days({ 1: push })))

    await waitFor(() => expect(getSplit).toHaveBeenCalledTimes(3))
    expect(
      within(screen.getByRole('listitem', { name: 'Friday' })).getByRole('button', { name: 'Friday workout' }),
    ).toHaveTextContent('Leg day')
  })

  it('ends with the second choice when one day is changed twice quickly', async () => {
    const user = userEvent.setup()
    let finish: () => void = () => undefined
    vi.mocked(assignSplitDay).mockReturnValueOnce(new Promise<void>((resolve) => (finish = resolve)))
    renderPage()
    await screen.findByRole('listitem', { name: 'Monday' })

    await user.click(screen.getByRole('button', { name: 'Tuesday workout' }))
    await user.click(screen.getByRole('option', { name: 'Push day' }))
    await user.click(screen.getByRole('button', { name: 'Tuesday workout' }))
    await user.click(screen.getByRole('option', { name: 'Leg day' }))
    expect(assignSplitDay).toHaveBeenCalledTimes(1)
    finish()

    await waitFor(() => expect(assignSplitDay).toHaveBeenLastCalledWith(2, 'w2'))
    await waitFor(() => expect(document.querySelector('.split-page__status')).toHaveTextContent('Saved'))
    expect(screen.getByRole('button', { name: 'Tuesday workout' })).toHaveTextContent('Leg day')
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
