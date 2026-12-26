import { act, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { expectNoA11yViolations } from '../../test/a11y'
import { SaveStatus } from './SaveStatus'
import { markEntry, rememberConfirmed, setTrouble, writeSets } from './setOutbox'

function store(exerciseId = 'e1', owner: string | null = 'ana') {
  writeSets({
    owner,
    sessionId: 's1',
    exerciseId,
    workoutName: 'Push',
    exerciseName: 'Bench Press',
    sets: [{ reps: 8, weightKg: 60 }],
    target: null,
  })
}

describe('SaveStatus', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('shows nothing while nothing waits', () => {
    render(<SaveStatus sessionId="s1" userId="ana" />)

    expect(screen.getByRole('status')).toBeEmptyDOMElement()
  })

  it('stays quiet for the first two seconds of a normal save', () => {
    vi.useFakeTimers()
    render(<SaveStatus sessionId="s1" userId="ana" />)

    act(() => store())
    void act(() => vi.advanceTimersByTime(1999))

    expect(screen.queryByText(/not sent yet/)).not.toBeInTheDocument()

    void act(() => vi.advanceTimersByTime(1))

    expect(screen.getByText('1 set not sent yet. They are kept on this phone.')).toBeInTheDocument()
  })

  it('shows at once when a save has failed and counts the sets', () => {
    render(<SaveStatus sessionId="s1" userId="ana" />)

    act(() => {
      setTrouble(true)
      rememberConfirmed('s1', 'e1', [])
      writeSets({
        owner: 'ana',
        sessionId: 's1',
        exerciseId: 'e1',
        workoutName: 'Push',
        exerciseName: 'Bench Press',
        sets: [
          { reps: 8, weightKg: 60 },
          { reps: 7, weightKg: 60 },
        ],
        target: null,
      })
    })

    expect(screen.getByText('2 sets not sent yet. They are kept on this phone.')).toBeInTheDocument()

    act(() => setTrouble(false))

    expect(screen.queryByText(/not sent yet/)).not.toBeInTheDocument()
  })

  it('asks to keep the page open when the phone cannot store the sets', () => {
    const storage = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('Full', 'QuotaExceededError')
    })
    render(<SaveStatus sessionId="s1" userId="ana" />)

    act(() => store())

    expect(screen.getByText('1 set not sent yet. Keep this page open.')).toBeInTheDocument()
    storage.mockRestore()
  })

  it('names sets the server refused and sets that wait for a decision', () => {
    render(<SaveStatus sessionId="s1" userId="ana" />)

    act(() => {
      store('e1')
      markEntry('s1', 'e1', 1, 'refused', 'No')
      store('e2')
      markEntry('s1', 'e2', 1, 'conflict', null)
    })

    expect(
      screen.getByText(
        '1 set could not be saved. They are kept on this phone. 1 set need your decision. They are kept on this phone.',
      ),
    ).toBeInTheDocument()
  })

  it('does not show the sets of another user', () => {
    render(<SaveStatus sessionId="s1" userId="ben" />)

    act(() => {
      setTrouble(true)
      store()
    })

    expect(screen.getByRole('status')).toBeEmptyDOMElement()
  })

  it('has no accessibility violations', async () => {
    render(<SaveStatus sessionId="s1" userId="ana" />)
    act(() => {
      setTrouble(true)
      store()
    })

    await expectNoA11yViolations()
  })
})
