import { describe, expect, it, vi } from 'vitest'
import type { SessionSetEntry } from '../../api/sessions'
import {
  adoptOwner,
  discardEntry,
  entriesForSession,
  entriesFromServer,
  listEntries,
  markEntry,
  mergeWaitingSets,
  parseSummaryKey,
  pendingCount,
  readEntry,
  recordSent,
  rememberConfirmed,
  removeEntry,
  retryRefused,
  setsMatch,
  subscribeOutbox,
  summaryKey,
  writeSets,
  type OutboxWrite,
} from './setOutbox'

const ONE: SessionSetEntry = { reps: 8, weightKg: 60 }
const TWO: SessionSetEntry = { reps: 7, weightKg: 60, repsInReserve: 2 }

function write(overrides: Partial<OutboxWrite> = {}) {
  return writeSets({
    owner: 'ana',
    sessionId: 's1',
    exerciseId: 'e1',
    workoutName: 'Push',
    exerciseName: 'Bench Press',
    sets: [ONE],
    target: null,
    ...overrides,
  })
}

describe('setOutbox', () => {
  it('stores one entry per exercise under its own key', () => {
    write()
    write({ exerciseId: 'e2' })

    expect(Object.keys(localStorage).sort()).toEqual(['gymrat_sets:s1:e1', 'gymrat_sets:s1:e2'])
    expect(readEntry('s1', 'e1')).toMatchObject({ owner: 'ana', sets: [ONE], state: 'waiting', change: 1 })
  })

  it('counts every change of an exercise', () => {
    write()
    const second = write({ sets: [ONE, TWO] })

    expect(second.change).toBe(2)
    expect(readEntry('s1', 'e1')?.sets).toEqual([ONE, TWO])
  })

  it('removes an entry only when its change number is the one that was sent', () => {
    const first = write()
    write({ sets: [ONE, TWO] })

    expect(removeEntry('s1', 'e1', first.change)).toBe(false)
    expect(readEntry('s1', 'e1')).not.toBeNull()
    expect(removeEntry('s1', 'e1', 2)).toBe(true)
    expect(readEntry('s1', 'e1')).toBeNull()
  })

  it('remembers what the server confirmed as the base of the next change', () => {
    write()
    removeEntry('s1', 'e1', 1)

    const next = write({ sets: [ONE, TWO] })

    expect(next.base).toEqual([ONE])
  })

  it('keeps the base of the change that began first', () => {
    rememberConfirmed('s1', 'e1', [ONE])
    write({ sets: [ONE, TWO] })
    const next = write({ sets: [ONE] })

    expect(next.base).toEqual([ONE])
  })

  it('records the lists that were sent without an answer, newest last, at most five', () => {
    const entry = write()
    for (let count = 0; count < 7; count += 1) {
      recordSent('s1', 'e1', entry.change)
    }
    recordSent('s1', 'e1', 99)

    expect(readEntry('s1', 'e1')?.sent).toHaveLength(5)
  })

  it('marks a state, but not on an entry that changed since', () => {
    write()
    markEntry('s1', 'e1', 1, 'refused', 'No')
    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'refused', message: 'No' })

    write()
    markEntry('s1', 'e1', 1, 'conflict', null)
    expect(readEntry('s1', 'e1')?.state).toBe('waiting')
  })

  it('waits again after an edit and after retryRefused', () => {
    write()
    markEntry('s1', 'e1', 1, 'refused', 'No')

    retryRefused()

    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'waiting', message: null })
  })

  it('claims an entry without an owner', () => {
    write({ owner: null })

    adoptOwner('s1', 'e1', 'ana')
    adoptOwner('s1', 'e1', 'ben')

    expect(readEntry('s1', 'e1')?.owner).toBe('ana')
  })

  it('shows an entry to its owner, and an entry without owner to whoever has the session', () => {
    write()
    write({ exerciseId: 'e2', owner: null })
    write({ sessionId: 's2' })

    expect(entriesForSession('s1', 'ana').map((entry) => entry.exerciseId)).toEqual(['e1', 'e2'])
    expect(entriesForSession('s1', 'ben').map((entry) => entry.exerciseId)).toEqual(['e2'])
    expect(pendingCount('s1', 'ana')).toBe(2)
  })

  it('ignores stored values that are not entries', () => {
    localStorage.setItem('gymrat_sets:s1:e1', '{broken')
    localStorage.setItem('gymrat_sets:s1:e2', '{"hello":1}')
    localStorage.setItem('other', 'x')

    expect(listEntries()).toEqual([])
  })

  it('discards an entry', () => {
    write()

    discardEntry('s1', 'e1')

    expect(listEntries()).toEqual([])
  })

  describe('when the phone refuses to store', () => {
    it('keeps the entry in memory and says so', () => {
      const store = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
        throw new DOMException('Full', 'QuotaExceededError')
      })

      write()

      expect(readEntry('s1', 'e1')?.sets).toEqual([ONE])
      expect(parseSummaryKey(summaryKey('s1', 'ana')).memoryOnly).toBe(true)
      expect(removeEntry('s1', 'e1', 1)).toBe(true)
      expect(listEntries()).toEqual([])
      store.mockRestore()
    })

    it('keeps the newer list when a write fails after an earlier good one', () => {
      write()
      const store = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
        throw new DOMException('Full', 'QuotaExceededError')
      })

      write({ sets: [ONE, TWO] })

      expect(readEntry('s1', 'e1')?.sets).toEqual([ONE, TWO])
      expect(removeEntry('s1', 'e1', 1)).toBe(false)
      expect(readEntry('s1', 'e1')?.sets).toEqual([ONE, TWO])
      store.mockRestore()
    })

    it('copes with a blocked storage', () => {
      const get = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
        throw new DOMException('Blocked', 'SecurityError')
      })
      const remove = vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
        throw new DOMException('Blocked', 'SecurityError')
      })
      const length = vi.spyOn(Storage.prototype, 'key').mockImplementation(() => {
        throw new DOMException('Blocked', 'SecurityError')
      })

      write()
      discardEntry('s1', 'e1')

      expect(listEntries()).toEqual([])
      get.mockRestore()
      remove.mockRestore()
      length.mockRestore()
    })
  })

  describe('summary', () => {
    it('counts sets that are not on the server by state', () => {
      rememberConfirmed('s1', 'e1', [ONE])
      write({ sets: [ONE, TWO, TWO] })
      write({ exerciseId: 'e2', sets: [ONE] })
      markEntry('s1', 'e2', 1, 'refused', 'No')
      write({ exerciseId: 'e3', sets: [] })
      markEntry('s1', 'e3', 1, 'conflict', null)

      expect(parseSummaryKey(summaryKey('s1', 'ana'))).toEqual({
        waiting: 2,
        refused: 1,
        conflict: 1,
        memoryOnly: false,
        trouble: false,
      })
    })
  })

  describe('subscription', () => {
    it('tells listeners about changes in this tab and in other tabs', () => {
      const listener = vi.fn()
      const stop = subscribeOutbox(listener)

      write()
      expect(listener).toHaveBeenCalledTimes(1)
      window.dispatchEvent(new StorageEvent('storage', { key: 'gymrat_sets:s1:e1' }))
      window.dispatchEvent(new StorageEvent('storage', { key: null }))
      window.dispatchEvent(new StorageEvent('storage', { key: 'other' }))
      expect(listener).toHaveBeenCalledTimes(3)

      stop()
      window.dispatchEvent(new StorageEvent('storage', { key: null }))
      expect(listener).toHaveBeenCalledTimes(3)
    })
  })

  describe('lists', () => {
    it('turns the server rows into entries in order', () => {
      expect(
        entriesFromServer([
          { setNumber: 2, reps: 7, weightKg: 60, repsInReserve: 2 },
          { setNumber: 1, reps: 8, weightKg: 60, repsInReserve: null },
        ]),
      ).toEqual([ONE, TWO])
      expect(entriesFromServer(undefined)).toEqual([])
    })

    it('compares reps, weight and reps in reserve, treating a missing reserve as null', () => {
      expect(setsMatch([ONE], [{ ...ONE, repsInReserve: null }])).toBe(true)
      expect(setsMatch([ONE], [TWO])).toBe(false)
      expect(setsMatch([ONE], [ONE, ONE])).toBe(false)
    })
  })

  describe('mergeWaitingSets', () => {
    it('puts waiting lists over the server lists and adds exercises the server does not have', () => {
      write({ sets: [ONE, TWO] })
      write({ exerciseId: 'e3', sets: [ONE] })
      const server = [
        { exerciseId: 'e1', sets: [{ setNumber: 1, reps: 8, weightKg: 60 }] },
        { exerciseId: 'e2', sets: [{ setNumber: 1, reps: 5, weightKg: 80 }] },
      ]

      expect(mergeWaitingSets(server, 's1', 'ana')).toEqual([
        {
          exerciseId: 'e1',
          sets: [
            { setNumber: 1, reps: 8, weightKg: 60 },
            { setNumber: 2, reps: 7, weightKg: 60, repsInReserve: 2 },
          ],
        },
        server[1],
        { exerciseId: 'e3', sets: [{ setNumber: 1, reps: 8, weightKg: 60 }] },
      ])
    })

    it('returns the server lists when nothing waits', () => {
      const server = [{ exerciseId: 'e1', sets: [] }]

      expect(mergeWaitingSets(server, 's1', 'ana')).toBe(server)
    })
  })
})
