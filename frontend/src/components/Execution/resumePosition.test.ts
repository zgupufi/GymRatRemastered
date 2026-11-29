import { afterEach, describe, expect, it, vi } from 'vitest'
import { forgetPosition, recallPosition, rememberPosition } from './resumePosition'

describe('resume position', () => {
  afterEach(() => {
    localStorage.clear()
    vi.restoreAllMocks()
  })

  it('remembers the exercise of a session until it is forgotten', () => {
    rememberPosition('s1', 2)
    expect(recallPosition('s1', 3)).toBe(2)

    forgetPosition()

    expect(recallPosition('s1', 3)).toBeNull()
  })

  it.each([
    ['another session', JSON.stringify({ sessionId: 's2', index: 1 })],
    ['an exercise that no longer exists', JSON.stringify({ sessionId: 's1', index: 3 })],
    ['a negative position', JSON.stringify({ sessionId: 's1', index: -1 })],
    ['a fraction', JSON.stringify({ sessionId: 's1', index: 1.5 })],
    ['a value that is not a number', JSON.stringify({ sessionId: 's1', index: '1' })],
    ['unreadable data', '{'],
  ])('ignores %s', (_, stored) => {
    localStorage.setItem('gymrat_workout_position', stored)

    expect(recallPosition('s1', 3)).toBeNull()
  })

  it('does nothing when storage is unavailable', () => {
    const fail = () => {
      throw new Error('blocked')
    }
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(fail)

    expect(() => rememberPosition('s1', 1)).not.toThrow()
    expect(recallPosition('s1', 3)).toBeNull()
    expect(() => forgetPosition()).not.toThrow()
  })
})
