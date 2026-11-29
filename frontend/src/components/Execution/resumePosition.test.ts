import { afterEach, describe, expect, it, vi } from 'vitest'
import { forgetPosition, recallPosition, rememberPosition } from './resumePosition'

describe('resume position', () => {
  afterEach(() => {
    localStorage.clear()
    vi.restoreAllMocks()
  })

  it('remembers the exercise of a session until it is forgotten', () => {
    rememberPosition('s1', 'e2')
    expect(recallPosition('s1')).toBe('e2')

    forgetPosition()

    expect(recallPosition('s1')).toBeNull()
  })

  it.each([
    ['another session', JSON.stringify({ sessionId: 's2', exerciseId: 'e1' })],
    ['an exercise id that is not text', JSON.stringify({ sessionId: 's1', exerciseId: 1 })],
    ['unreadable data', '{'],
  ])('ignores %s', (_, stored) => {
    localStorage.setItem('gymrat_workout_position', stored)

    expect(recallPosition('s1')).toBeNull()
  })

  it('does nothing when storage is unavailable', () => {
    const fail = () => {
      throw new Error('blocked')
    }
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(fail)

    expect(() => rememberPosition('s1', 'e1')).not.toThrow()
    expect(recallPosition('s1')).toBeNull()
    expect(() => forgetPosition()).not.toThrow()
  })
})
