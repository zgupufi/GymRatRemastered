import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { expectNoA11yViolations } from '../../test/a11y'
import { LostSets } from './LostSets'
import { listEntries, markEntry, readEntry, writeSets } from './setOutbox'

const auth = {
  status: 'authenticated',
  sessionExpired: false,
  user: {
    id: 'ana',
    firstName: 'Ana',
    lastName: null,
    email: 'ana@example.com',
    weightUnit: 0,
    defaultRestTimeSeconds: 90,
    trainingLevel: null,
  },
} as unknown as AuthApi

function store(owner: string, gone: boolean) {
  const entry = writeSets({
    owner,
    sessionId: 's1',
    exerciseId: 'e1',
    workoutName: 'Push',
    exerciseName: 'Bench Press',
    sets: [{ reps: 8, weightKg: 60 }],
    target: null,
  })
  if (gone) {
    markEntry('s1', 'e1', entry.change, 'refused', 'This workout no longer exists.')
    const stored = JSON.parse(localStorage.getItem('gymrat_sets:s1:e1') ?? '{}') as object
    localStorage.setItem('gymrat_sets:s1:e1', JSON.stringify({ ...stored, gone: true }))
  }
}

function renderCard() {
  return render(
    <AuthContext.Provider value={auth}>
      <LostSets unit={WeightUnit.Kilograms} />
    </AuthContext.Provider>,
  )
}

describe('LostSets', () => {
  afterEach(() => cleanup())

  it('shows nothing when no workout is missing', () => {
    store('ana', false)
    renderCard()
    expect(screen.queryByRole('region')).not.toBeInTheDocument()
  })

  it('lists the sets of a workout that no longer exists and removes them on request', async () => {
    store('ana', true)
    const user = userEvent.setup()
    renderCard()

    expect(screen.getByRole('region', { name: 'Sets that could not be saved' })).toHaveTextContent(
      'Push · Bench Press: 1 set',
    )
    await expectNoA11yViolations()
    await user.click(screen.getByRole('button', { name: 'Remove Bench Press sets of Push' }))
    await user.click(await screen.findByRole('button', { name: 'Keep them' }))
    expect(listEntries()).toHaveLength(1)

    await user.click(screen.getByRole('button', { name: 'Remove Bench Press sets of Push' }))
    await user.click(await screen.findByRole('button', { name: 'Remove them' }))

    expect(screen.queryByRole('region')).not.toBeInTheDocument()
    expect(listEntries()).toEqual([])
  })

  it('does not show the sets of another user', () => {
    store('bob', true)
    renderCard()
    expect(screen.queryByRole('region')).not.toBeInTheDocument()
  })

  it('lets the user decide a conflict of a finished workout from the card', async () => {
    const entry = writeSets({
      owner: 'ana',
      sessionId: 's1',
      exerciseId: 'e1',
      workoutName: 'Push',
      exerciseName: 'Bench Press',
      sets: [{ reps: 8, weightKg: 60 }],
      target: null,
    })
    markEntry('s1', 'e1', entry.change, 'conflict', 'Logged on two devices.', { theirs: [{ reps: 5, weightKg: 80 }] })
    const user = userEvent.setup()
    renderCard()

    await user.click(screen.getByRole('button', { name: 'Review Bench Press sets of Push' }))
    const dialog = await screen.findByRole('dialog')
    expect(dialog).toHaveTextContent('80 kg × 5')
    await user.click(screen.getByRole('button', { name: "Keep this phone's sets" }))

    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'waiting', base: [{ reps: 5, weightKg: 80 }] })
  })

  it('takes the other sets from the card', async () => {
    const entry = writeSets({
      owner: 'ana',
      sessionId: 's1',
      exerciseId: 'e1',
      workoutName: 'Push',
      exerciseName: 'Bench Press',
      sets: [{ reps: 8, weightKg: 60 }],
      target: null,
    })
    markEntry('s1', 'e1', entry.change, 'conflict', 'Logged on two devices.', { theirs: [{ reps: 5, weightKg: 80 }] })
    const user = userEvent.setup()
    renderCard()

    await user.click(screen.getByRole('button', { name: 'Review Bench Press sets of Push' }))
    await user.click(await screen.findByRole('button', { name: 'Use the other sets' }))

    expect(listEntries()).toEqual([])
  })

  it('shows sets the server refused with the reason', () => {
    const entry = writeSets({
      owner: 'ana',
      sessionId: 's1',
      exerciseId: 'e1',
      workoutName: 'Push',
      exerciseName: 'Bench Press',
      sets: [{ reps: 8, weightKg: 60 }],
      target: null,
    })
    markEntry('s1', 'e1', entry.change, 'refused', 'This exercise was removed.')
    renderCard()

    expect(screen.getByRole('region')).toHaveTextContent('This exercise was removed.')
  })
})
