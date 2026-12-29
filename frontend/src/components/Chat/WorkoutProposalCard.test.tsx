import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { sendChatMessage } from '../../api/chat'
import { ApiError } from '../../api/client'
import { applySuggestion, dismissSuggestion, getPendingSuggestions, type CoachSuggestion } from '../../api/coach'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'
import { expectNoA11yViolations } from '../../test/a11y'
import { ActiveWorkoutContext, type ActiveWorkoutState } from '../ActiveWorkout/ActiveWorkoutContext'
import { ChatWidget } from './ChatWidget'
import { saveChatEntries } from './chatStorage'

vi.mock('../../api/chat', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../api/chat')>()),
  sendChatMessage: vi.fn(),
}))
vi.mock('../../api/coach')
vi.mock('../../lib/workoutsChanged', () => ({ announceWorkoutsChanged: vi.fn() }))

const emptyValues = {
  exerciseId: null,
  exerciseName: '',
  targetSets: null,
  repsMin: null,
  repsMax: null,
  weightStepKg: null,
  currentTargetSets: null,
  currentRepsMin: null,
  currentRepsMax: null,
  currentWeightStepKg: null,
  rationale: 'As asked.',
  status: 'Pending' as const,
}

type ProposalExercise = CoachSuggestion['exercises'][number]

function exercise(
  name: string,
  targetSets: number,
  change: ProposalExercise['change'] = 'Kept',
  previousTargetSets: number | null = null,
  values: Partial<ProposalExercise> = {},
): ProposalExercise {
  return {
    exerciseId: name,
    exerciseName: name,
    targetSets,
    previousTargetSets,
    repsMin: 8,
    previousRepsMin: null,
    repsMax: 12,
    previousRepsMax: null,
    weightStepKg: 2.5,
    previousWeightStepKg: null,
    position: 1,
    previousPosition: null,
    change,
    ...values,
  }
}

const rowTexts = () =>
  within(replacementCard())
    .getAllByRole('listitem')
    .map((row) => row.textContent)

const deletion: CoachSuggestion = {
  ...emptyValues,
  id: 'd1',
  kind: 'DeleteWorkout',
  workoutId: 'w1',
  workoutName: 'Leg Day',
  exercises: [exercise('Barbell squat', 4), exercise('Romanian deadlift', 3), exercise('Leg press', 1)],
  scheduledDays: [5],
  sessionCount: 12,
}

const replacement: CoachSuggestion = {
  ...emptyValues,
  id: 'r1',
  kind: 'ReplaceExercises',
  workoutId: 'w2',
  workoutName: 'Push Day',
  exercises: [
    exercise('Bench press', 4),
    exercise('Overhead press', 4, 'Kept', 3),
    exercise('Incline dumbbell press', 3, 'Removed'),
    exercise('Cable fly', 3, 'Removed'),
    exercise('Weighted dips', 3, 'Added'),
  ],
  scheduledDays: [],
  sessionCount: 0,
}

async function propose(...suggestions: CoachSuggestion[]) {
  return proposeWith(null, ...suggestions)
}

async function proposeWith(active: ActiveWorkoutState | null, ...suggestions: CoachSuggestion[]) {
  vi.mocked(sendChatMessage).mockResolvedValue({ reply: 'Review it.', workoutsChanged: false, suggestions })
  vi.mocked(getPendingSuggestions).mockResolvedValue({
    items: suggestions,
    page: 1,
    pageSize: 100,
    totalCount: suggestions.length,
  })
  const user = userEvent.setup()
  render(
    <ActiveWorkoutContext.Provider value={active ?? { status: 'none' }}>
      <ChatWidget owner="ana" hidden={false} />
    </ActiveWorkoutContext.Provider>,
  )
  await user.click(screen.getByRole('button', { name: 'Open GymRat Coach' }))
  await user.type(screen.getByRole('textbox'), 'Change it{Enter}')
  await screen.findByText('Review it.')
  return user
}

const deletionCard = () => screen.getByRole('region', { name: 'Proposed deletion for Leg Day' })
const replacementCard = () => screen.getByRole('region', { name: 'Proposed change for Push Day' })

describe('Coach workout proposals', () => {
  beforeEach(() => {
    vi.mocked(applySuggestion).mockResolvedValue(undefined)
    vi.mocked(dismissSuggestion).mockResolvedValue(undefined)
  })

  afterEach(() => {
    sessionStorage.clear()
    vi.resetAllMocks()
  })

  const running = (workoutId: string) =>
    ({
      status: 'active',
      sessionId: 's1',
      startedAt: 0,
      workout: { id: workoutId, name: 'Leg Day' },
      exercises: [],
    }) as unknown as ActiveWorkoutState

  it('warns and disables Delete while that workout is running', async () => {
    await proposeWith(running('w1'), deletion)

    expect(within(deletionCard()).getByText(/You are doing this workout right now/)).toBeInTheDocument()
    expect(within(deletionCard()).getByRole('button', { name: 'Delete workout' })).toBeDisabled()
    expect(within(deletionCard()).getByRole('button', { name: 'Keep it' })).toBeEnabled()
  })

  it('keeps Delete disabled while the running workout is still loading', async () => {
    await proposeWith({ status: 'loading' }, deletion)

    expect(within(deletionCard()).getByRole('button', { name: 'Delete workout' })).toBeDisabled()
    expect(within(deletionCard()).queryByText(/right now/)).not.toBeInTheDocument()
  })

  it('changes nothing for a different running workout', async () => {
    await proposeWith(running('other'), deletion)

    expect(within(deletionCard()).queryByText(/right now/)).not.toBeInTheDocument()
    expect(within(deletionCard()).getByRole('button', { name: 'Delete workout' })).toBeEnabled()
  })

  it('says the workout was deleted when a second apply finds nothing', async () => {
    vi.mocked(applySuggestion).mockRejectedValue(
      new ApiError(404, 'gone', 'BLException_CoachService_SuggestionNotFound'),
    )
    const user = await propose(deletion)

    await user.click(within(deletionCard()).getByRole('button', { name: 'Delete workout' }))

    expect(await within(deletionCard()).findByText('Leg Day was deleted.')).toBeInTheDocument()
  })

  it('describes what a deletion removes before anything happens', async () => {
    await propose(deletion)
    const card = within(deletionCard())

    expect(card.getByText('Proposed deletion')).toBeInTheDocument()
    expect(card.getByText('3 exercises · scheduled on Friday · used in 12 sessions')).toBeInTheDocument()
    expect(card.getAllByRole('listitem').map((row) => row.textContent)).toEqual([
      'Barbell squat4 sets',
      'Romanian deadlift3 sets',
      'Leg press1 set',
    ])
    expect(
      card.getByText(
        'Your 12 past sessions stay in your history. Friday will become a rest day in your split. This cannot be undone.',
      ),
    ).toBeInTheDocument()
    expect(card.getAllByRole('button').map((button) => button.textContent)).toEqual(['Keep it', 'Delete workout'])
    expect(applySuggestion).not.toHaveBeenCalled()
  })

  it('names every scheduled day in week order and uses the singular for one session', async () => {
    await propose({ ...deletion, scheduledDays: [5, 1, 3], sessionCount: 1 })
    const card = within(deletionCard())

    expect(
      card.getByText('3 exercises · scheduled on Monday, Wednesday and Friday · used in 1 session'),
    ).toBeInTheDocument()
    expect(
      card.getByText(
        'Your past session stays in your history. Monday, Wednesday and Friday will become rest days in your split. This cannot be undone.',
      ),
    ).toBeInTheDocument()
  })

  it('leaves out the schedule, history and list that do not exist', async () => {
    await propose({ ...deletion, exercises: [], scheduledDays: [], sessionCount: 0 })
    const card = within(deletionCard())

    expect(card.getByText('0 exercises')).toBeInTheDocument()
    expect(card.getByText('This cannot be undone.')).toBeInTheDocument()
    expect(card.queryByRole('list')).not.toBeInTheDocument()
  })

  it('deletes only after confirmation and expires other cards the deletion removed', async () => {
    const other: CoachSuggestion = { ...replacement, workoutId: 'w1', workoutName: 'Leg Day' }
    const user = await propose(deletion, other)
    vi.mocked(getPendingSuggestions).mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0 })

    await user.click(within(deletionCard()).getByRole('button', { name: 'Delete workout' }))

    expect(await within(deletionCard()).findByText('Deleted')).toBeInTheDocument()
    expect(within(deletionCard()).getByText('Deletion')).toBeInTheDocument()
    expect(applySuggestion).toHaveBeenCalledWith('d1')
    expect(announceWorkoutsChanged).toHaveBeenCalledTimes(1)
    const expired = screen.getByRole('region', { name: 'Proposed change for Leg Day' })
    expect(within(expired).getByText('No longer available')).toBeInTheDocument()
    expect(within(expired).getByText('Leg Day was deleted.')).toBeInTheDocument()
    expect(within(expired).queryByText(/Ask the coach again/)).not.toBeInTheDocument()
  })

  it('leaves proposals for other workouts pending after a deletion', async () => {
    const user = await propose(deletion, replacement)

    await user.click(within(deletionCard()).getByRole('button', { name: 'Delete workout' }))

    expect(await within(deletionCard()).findByText('Deleted')).toBeInTheDocument()
    expect(within(replacementCard()).getByRole('button', { name: 'Apply' })).toBeEnabled()
  })

  it('refreshes workouts and other cards when an apply already reached the server', async () => {
    vi.mocked(applySuggestion)
      .mockRejectedValueOnce(new ApiError(0, 'offline'))
      .mockRejectedValue(new ApiError(400, 'Gone.', 'BLException_CoachService_SuggestionNotFound'))
    const other: CoachSuggestion = { ...replacement, workoutId: 'w1', workoutName: 'Leg Day' }
    const user = await propose(deletion, other)
    await user.click(within(deletionCard()).getByRole('button', { name: 'Delete workout' }))
    await screen.findByRole('button', { name: 'Delete workout' })
    vi.mocked(getPendingSuggestions).mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0 })

    await user.click(within(deletionCard()).getByRole('button', { name: 'Delete workout' }))

    expect(await within(deletionCard()).findByText('No longer available')).toBeInTheDocument()
    expect(announceWorkoutsChanged).toHaveBeenCalledTimes(1)
    const otherCard = screen.getByRole('region', { name: 'Proposed change for Leg Day' })
    expect(await within(otherCard).findByText('No longer available')).toBeInTheDocument()
  })

  it('does not expire a card that arrives while the open-chat check is in flight', async () => {
    saveChatEntries('ana', [
      { id: 0, kind: 'user', content: 'Help' },
      { id: 1, kind: 'assistant', content: 'Earlier.', suggestions: [deletion] },
    ])
    let answer: (page: Awaited<ReturnType<typeof getPendingSuggestions>>) => void = () => undefined
    vi.mocked(getPendingSuggestions).mockReturnValue(new Promise((resolve) => (answer = resolve)))
    vi.mocked(sendChatMessage).mockResolvedValue({
      reply: 'Review it.',
      workoutsChanged: false,
      suggestions: [replacement],
    })
    const user = userEvent.setup()
    render(<ChatWidget owner="ana" hidden={false} />)
    await user.click(screen.getByRole('button', { name: 'Open GymRat Coach' }))
    await user.type(screen.getByRole('textbox'), 'Change it{Enter}')
    await screen.findByText('Review it.')

    await act(async () => answer({ items: [replacement], page: 1, pageSize: 100, totalCount: 1 }))

    expect(within(deletionCard()).getByText('No longer available')).toBeInTheDocument()
    expect(within(replacementCard()).getByRole('button', { name: 'Apply' })).toBeEnabled()
  })

  it('keeps keyboard focus on the card after it is resolved', async () => {
    const user = await propose(replacement)

    within(replacementCard()).getByRole('button', { name: 'Not now' }).focus()
    await user.keyboard('{Enter}')

    await within(replacementCard()).findByText('Not applied')
    expect(replacementCard()).toHaveFocus()
  })

  it('uses the singular verb when one exercise becomes several', async () => {
    await propose({ ...replacement, exercises: [exercise('Bench press', 4), exercise('Dips', 3, 'Added')] })

    expect(screen.getByText('Replaces the exercise list · 1 exercise becomes 2')).toBeInTheDocument()
  })

  it('keeps the workout when the deletion is refused', async () => {
    const user = await propose(deletion)

    await user.click(within(deletionCard()).getByRole('button', { name: 'Keep it' }))

    expect(await within(deletionCard()).findByText('Not applied')).toBeInTheDocument()
    expect(dismissSuggestion).toHaveBeenCalledWith('d1')
    expect(applySuggestion).not.toHaveBeenCalled()
    expect(announceWorkoutsChanged).not.toHaveBeenCalled()
  })

  it('groups a replacement into what stays, goes and arrives', async () => {
    await propose(replacement)
    const card = within(replacementCard())

    expect(card.getByText('Replaces the exercise list · 4 exercises become 3')).toBeInTheDocument()
    expect(card.getByText('Stays')).toBeInTheDocument()
    expect(card.getByText('Removed')).toBeInTheDocument()
    expect(card.getByText('Added')).toBeInTheDocument()
    expect(card.getAllByRole('listitem').map((row) => row.textContent)).toEqual([
      'Bench press4 sets',
      'Overhead pressfrom 3 →  to 4 sets',
      '−Incline dumbbell press3 sets',
      '−Cable fly3 sets',
      '+Weighted dips3 sets8–12 reps2.5 kg step',
    ])
    expect(card.getByText('Cable fly').tagName).toBe('S')
    expect(card.getByText('Logged sets for the removed exercises stay in your history.')).toBeInTheDocument()
  })

  it('hides group headings and the history note when exercises only get new values', async () => {
    await propose({ ...replacement, exercises: [exercise('Bench press', 5, 'Kept', 4)] })
    const card = within(replacementCard())

    expect(card.getByText('Changes 1 of 1 exercise')).toBeInTheDocument()
    expect(card.queryByText('Stays')).not.toBeInTheDocument()
    expect(card.queryByText('Removed')).not.toBeInTheDocument()
    expect(card.queryByText('Added')).not.toBeInTheDocument()
    expect(card.queryByText(/Logged sets/)).not.toBeInTheDocument()
  })

  it('shows old and new rep ranges and weight steps under each changed exercise', async () => {
    await propose({
      ...replacement,
      exercises: [
        exercise('Bench press', 4, 'Kept', null, {
          repsMin: 5,
          previousRepsMin: 8,
          repsMax: 8,
          previousRepsMax: 12,
          weightStepKg: 5,
          previousWeightStepKg: 2.5,
        }),
        exercise('Overhead press', 3, 'Kept', null, { repsMax: 15, previousRepsMax: 12, position: 2 }),
        exercise('Row', 3, 'Kept', null, { repsMin: 6, previousRepsMin: 8, position: 3 }),
        exercise('Cable fly', 3, 'Kept', null, { position: 4 }),
      ],
    })

    expect(screen.getByText('Changes 3 of 4 exercises')).toBeInTheDocument()
    expect(rowTexts()).toEqual([
      'Bench press4 setsReps from 8–12 →  to 5–8Weight step from 2.5 →  to 5 kg',
      'Overhead press3 setsReps from 8–12 →  to 8–15',
      'Row3 setsReps from 8–12 →  to 6–12',
      'Cable fly3 sets',
    ])
  })

  it('shows the resulting numbered order and where moved exercises were', async () => {
    await propose({
      ...replacement,
      exercises: [
        exercise('Overhead press', 4, 'Kept', 3, { position: 1, previousPosition: 2 }),
        exercise('Bench press', 4, 'Kept', null, { position: 3, previousPosition: 1 }),
        exercise('Cable fly', 3, 'Removed', null, { position: 3 }),
        exercise('Weighted dips', 3, 'Added', null, { position: 2 }),
      ],
    })
    const card = within(replacementCard())

    expect(card.getByText('Replaces the exercise list · 3 exercises · new order')).toBeInTheDocument()
    expect(card.getByText('New order')).toBeInTheDocument()
    expect(card.queryByText('Stays')).not.toBeInTheDocument()
    expect(card.queryByText('Added')).not.toBeInTheDocument()
    expect(rowTexts()).toEqual([
      '1Overhead presswas 2ndfrom 3 →  to 4 sets',
      '+Added: Weighted dips3 sets8–12 reps2.5 kg step',
      '3Bench presswas 1st4 sets',
      '−Cable fly3 sets',
    ])
  })

  it('reads the new position numbers to screen readers but not the plus and minus marks', async () => {
    await propose({
      ...replacement,
      exercises: [
        exercise('Overhead press', 3, 'Kept', null, { previousPosition: 2 }),
        exercise('Weighted dips', 3, 'Added', null, { position: 2 }),
      ],
    })
    const card = within(replacementCard())

    expect(card.getByText('1')).not.toHaveAttribute('aria-hidden')
    expect(card.getByText('+')).toHaveAttribute('aria-hidden', 'true')
  })

  it('shows a stored proposal from before values were sent without empty details', async () => {
    await propose({
      ...replacement,
      exercises: [
        { exerciseId: 'a', exerciseName: 'Bench press', targetSets: 4, previousTargetSets: null, change: 'Kept' },
        { exerciseId: 'b', exerciseName: 'Weighted dips', targetSets: 3, previousTargetSets: null, change: 'Added' },
      ] as CoachSuggestion['exercises'],
    })

    expect(rowTexts()).toEqual(['Bench press4 sets', '+Weighted dips3 sets'])
  })

  it.each([
    [3, '3rd'],
    [4, '4th'],
    [11, '11th'],
    [12, '12th'],
    [13, '13th'],
    [21, '21st'],
  ])('names previous position %i as %s', async (previousPosition, label) => {
    await propose({ ...replacement, exercises: [exercise('Bench press', 4, 'Kept', null, { previousPosition })] })

    expect(screen.getByText(`was ${label}`)).toBeInTheDocument()
  })

  it('has no accessibility violations with a new order and new values', async () => {
    await propose({
      ...replacement,
      exercises: [
        exercise('Overhead press', 4, 'Kept', 3, { previousPosition: 2 }),
        exercise('Weighted dips', 3, 'Added', null, { position: 2 }),
      ],
    })

    await expectNoA11yViolations()
  })

  it('applies a replacement', async () => {
    const user = await propose(replacement)

    await user.click(within(replacementCard()).getByRole('button', { name: 'Apply' }))

    expect(await within(replacementCard()).findByText('Applied')).toBeInTheDocument()
    expect(applySuggestion).toHaveBeenCalledWith('r1')
    expect(announceWorkoutsChanged).toHaveBeenCalledTimes(1)
  })

  it('dismisses a replacement', async () => {
    const user = await propose(replacement)

    await user.click(within(replacementCard()).getByRole('button', { name: 'Not now' }))

    expect(await within(replacementCard()).findByText('Not applied')).toBeInTheDocument()
    expect(dismissSuggestion).toHaveBeenCalledWith('r1')
  })

  it.each([
    [deletion, 'Delete workout', 'Could not delete Leg Day. Check your connection and try again.'],
    [replacement, 'Apply', 'Could not apply the change to Push Day. Check your connection and try again.'],
  ])('explains a connection failure and allows another try ($kind)', async (suggestion, button, message) => {
    vi.mocked(applySuggestion).mockRejectedValue(new ApiError(0, 'offline'))
    const user = await propose(suggestion)

    await user.click(screen.getByRole('button', { name: button }))

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
    expect(screen.getByRole('button', { name: button })).toBeEnabled()
  })

  it('shows a server error that leaves the proposal pending', async () => {
    vi.mocked(applySuggestion).mockRejectedValue(new ApiError(500, 'boom'))
    const user = await propose(deletion)

    await user.click(screen.getByRole('button', { name: 'Delete workout' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The server ran into an issue. Please try again in a moment.',
    )
  })

  it('says the workout was edited when the proposal is stale', async () => {
    vi.mocked(applySuggestion).mockRejectedValue(
      new ApiError(400, 'Stale.', 'BLException_CoachService_SuggestionStale'),
    )
    const user = await propose(replacement)

    await user.click(screen.getByRole('button', { name: 'Apply' }))

    const card = within(replacementCard())
    expect(await card.findByText('No longer available')).toBeInTheDocument()
    expect(
      card.getByText(
        'Push Day was edited after this was suggested. Ask the coach again to get an up to date proposal.',
      ),
    ).toBeInTheDocument()
    expect(card.queryByRole('button')).not.toBeInTheDocument()
    expect(announceWorkoutsChanged).not.toHaveBeenCalled()
  })

  it.each(['BLException_CoachService_SuggestionNotPending', 'BLException_CoachService_SuggestionNotFound'])(
    'closes a proposal the server no longer has without claiming an edit (%s)',
    async (code) => {
      vi.mocked(dismissSuggestion).mockRejectedValue(new ApiError(400, 'Gone.', code))
      const user = await propose(deletion)

      await user.click(screen.getByRole('button', { name: 'Keep it' }))

      expect(await screen.findByText('No longer available')).toBeInTheDocument()
      expect(screen.getByText('Ask the coach again to get an up to date proposal.')).toBeInTheDocument()
    },
  )

  it('has no accessibility violations', async () => {
    await propose(deletion, replacement)

    await expectNoA11yViolations()
  })
})
