import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { expectNoA11yViolations } from '../../test/a11y'
import { LostSets } from './LostSets'
import { listEntries, markEntry, writeSets } from './setOutbox'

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
      <LostSets />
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

    expect(screen.queryByRole('region')).not.toBeInTheDocument()
    expect(listEntries()).toEqual([])
  })

  it('does not show the sets of another user', () => {
    store('bob', true)
    renderCard()
    expect(screen.queryByRole('region')).not.toBeInTheDocument()
  })
})
