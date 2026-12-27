import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/client'
import { getActiveSession, saveExerciseSets, type SessionSetEntry } from '../../api/sessions'
import {
  entriesForSession,
  listEntries,
  parseSummaryKey,
  readEntry,
  summaryKey,
  writeSets,
  type OutboxWrite,
} from './setOutbox'
import { configureSetSync, flushSets, onSessionOver } from './setSync'

vi.mock('../../api/sessions')

const SET: SessionSetEntry = { reps: 8, weightKg: 60 }

function write(overrides: Partial<OutboxWrite> = {}) {
  return writeSets({
    owner: 'ana',
    sessionId: 's1',
    exerciseId: 'e1',
    workoutName: 'Push',
    exerciseName: 'Bench Press',
    sets: [SET],
    target: null,
    ...overrides,
  })
}

describe('setSync', () => {
  beforeEach(() => {
    vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: null,
      workoutId: null,
      startedAt: null,
      readiness: null,
      exercises: [],
    })
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.clearAllMocks()
  })

  it('sends a stored list and removes it after the answer', async () => {
    configureSetSync(true, 'ana')
    write()

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET])
    expect(listEntries()).toEqual([])
  })

  it('sends the served target with the list', async () => {
    configureSetSync(true, 'ana')
    const target = { weightKg: 60, reps: 8, reason: 'IncreaseWeight' as const }
    write({ target })

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET], target)
  })

  it('sends an empty list, so an undone set cannot stay on the server', async () => {
    configureSetSync(true, 'ana')
    write({ sets: [] })

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [])
  })

  it('keeps a list that could not be sent and sends it on the next round', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
    write()

    await flushSets()

    expect(listEntries()).toHaveLength(1)
    expect(parseSummaryKey(summaryKey('s1', 'ana')).trouble).toBe(true)

    await flushSets()

    expect(listEntries()).toEqual([])
    expect(parseSummaryKey(summaryKey('s1', 'ana')).trouble).toBe(false)
  })

  it.each([401, 408, 429, 500, 503])('treats %i as a reason to try again later', async (status) => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(status, 'Later'))
    write()

    await flushSets()

    expect(readEntry('s1', 'e1')?.state).toBe('waiting')
  })

  it('treats the request limit answer as a reason to try again later', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(
      new ApiError(400, 'Too many requests', 'BLException_AuthService_TooManyAttempts'),
    )
    write()

    await flushSets()

    expect(readEntry('s1', 'e1')?.state).toBe('waiting')
  })

  it('treats a timeout as a reason to try again later', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new DOMException('Timed out', 'TimeoutError'))
    write()

    await flushSets()

    expect(readEntry('s1', 'e1')?.state).toBe('waiting')
  })

  it('marks a refused list, goes on with the next exercise and does not send the refused one again', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Not allowed', 'BLException_Other'))
    write()
    write({ exerciseId: 'e2' })

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledTimes(2)
    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'refused', message: 'Not allowed' })
    expect(readEntry('s1', 'e2')).toBeNull()

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledTimes(2)
  })

  it('keeps the sets and tells listeners when the workout is already over', async () => {
    configureSetSync(true, 'ana')
    const heard = vi.fn()
    onSessionOver(heard)
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(
      new ApiError(409, 'Over', 'BLException_SessionsService_SessionAlreadyFinished'),
    )
    write()

    await flushSets()

    expect(heard).toHaveBeenCalledWith('s1')
    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'refused' })
  })

  it('sends a list that changed during a save after it, and the older answer does not remove it', async () => {
    configureSetSync(true, 'ana')
    let answer!: () => void
    vi.mocked(saveExerciseSets).mockReturnValueOnce(
      new Promise<void>((resolve) => {
        answer = resolve
      }),
    )
    write()
    const first = flushSets()
    await vi.waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(1))

    write({ sets: [SET, { reps: 7, weightKg: 60 }] })
    const second = flushSets()
    answer()
    await Promise.all([first, second])

    expect(saveExerciseSets).toHaveBeenCalledTimes(2)
    expect(saveExerciseSets).toHaveBeenLastCalledWith('s1', 'e1', [SET, { reps: 7, weightKg: 60 }])
    expect(listEntries()).toEqual([])
  })

  it('does not send or show the entry of another user, and sends it when that user signs in again', async () => {
    configureSetSync(true, 'ben')
    write()

    await flushSets()

    expect(saveExerciseSets).not.toHaveBeenCalled()
    expect(entriesForSession('s1', 'ben')).toEqual([])
    expect(parseSummaryKey(summaryKey('s1', 'ben')).waiting).toBe(0)

    configureSetSync(false, null)
    configureSetSync(true, 'ana')
    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET])
    expect(listEntries()).toEqual([])
  })

  it('sends nothing while nobody is signed in', async () => {
    write()

    await flushSets()

    expect(saveExerciseSets).not.toHaveBeenCalled()
    expect(listEntries()).toHaveLength(1)
  })

  describe('an entry without an owner', () => {
    it('is sent and claimed when its session is the open session of the user', async () => {
      vi.mocked(getActiveSession).mockResolvedValue({
        sessionId: 's1',
        workoutId: 'w1',
        startedAt: null,
        readiness: null,
        exercises: [],
      })
      configureSetSync(true, 'ana')
      write({ owner: null })

      await flushSets()

      expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET])
    })

    it('is claimed by the user while it is still waiting', async () => {
      vi.mocked(getActiveSession).mockResolvedValue({
        sessionId: 's1',
        workoutId: 'w1',
        startedAt: null,
        readiness: null,
        exercises: [],
      })
      configureSetSync(true, 'ana')
      vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
      write({ owner: null })

      await flushSets()

      expect(readEntry('s1', 'e1')?.owner).toBe('ana')
    })

    it('is sent when the backend sends no user id, and stays without an owner', async () => {
      vi.mocked(getActiveSession).mockResolvedValue({
        sessionId: 's1',
        workoutId: 'w1',
        startedAt: null,
        readiness: null,
        exercises: [],
      })
      configureSetSync(true, null)
      vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
      write({ owner: null })

      await flushSets()

      expect(readEntry('s1', 'e1')?.owner).toBeNull()
      await flushSets()
      expect(listEntries()).toEqual([])
    })

    it('is left alone when another session is open', async () => {
      configureSetSync(true, 'ana')
      write({ owner: null })

      await flushSets()

      expect(saveExerciseSets).not.toHaveBeenCalled()
      expect(listEntries()).toHaveLength(1)
    })

    it('waits when the open session cannot be read', async () => {
      vi.mocked(getActiveSession).mockRejectedValue(new ApiError(0, 'Network request failed'))
      configureSetSync(true, 'ana')
      write({ owner: null })

      await flushSets()

      expect(saveExerciseSets).not.toHaveBeenCalled()
      expect(parseSummaryKey(summaryKey('s1', 'ana')).trouble).toBe(true)
    })
  })

  describe('retries', () => {
    it('try again after 5, 15, 30 and then every 60 seconds, and stop once everything is sent', async () => {
      vi.useFakeTimers()
      configureSetSync(true, 'ana')
      vi.mocked(saveExerciseSets).mockRejectedValue(new ApiError(0, 'Network request failed'))
      write()

      await flushSets()
      expect(saveExerciseSets).toHaveBeenCalledTimes(1)

      for (const [seconds, calls] of [
        [5, 2],
        [15, 3],
        [30, 4],
        [60, 5],
        [60, 6],
      ] as const) {
        await vi.advanceTimersByTimeAsync(seconds * 1000 - 1)
        expect(saveExerciseSets).toHaveBeenCalledTimes(calls - 1)
        await vi.advanceTimersByTimeAsync(1)
        expect(saveExerciseSets).toHaveBeenCalledTimes(calls)
      }

      vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
      await vi.advanceTimersByTimeAsync(60_000)
      expect(listEntries()).toEqual([])

      await vi.advanceTimersByTimeAsync(10 * 60_000)
      expect(saveExerciseSets).toHaveBeenCalledTimes(7)
      expect(vi.getTimerCount()).toBe(0)
    })

    it('start no timer while nothing waits', async () => {
      vi.useFakeTimers()
      configureSetSync(true, 'ana')

      await flushSets()

      expect(vi.getTimerCount()).toBe(0)
    })

    it('start no timer while the page is hidden', async () => {
      vi.useFakeTimers()
      Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'hidden' })
      configureSetSync(true, 'ana')
      vi.mocked(saveExerciseSets).mockRejectedValue(new ApiError(0, 'Network request failed'))
      write()

      await flushSets()

      const calls = vi.mocked(saveExerciseSets).mock.calls.length
      await vi.advanceTimersByTimeAsync(10 * 60_000)
      expect(saveExerciseSets).toHaveBeenCalledTimes(calls)
      Reflect.deleteProperty(document, 'visibilityState')
    })

    it('send a refused list again after the app starts again', async () => {
      configureSetSync(true, 'ana')
      vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Not allowed'))
      write()
      await flushSets()
      expect(readEntry('s1', 'e1')?.state).toBe('refused')

      configureSetSync(false, null)
      const { resetSetSync } = await import('./setSync')
      resetSetSync()
      configureSetSync(true, 'ana')
      await flushSets()

      expect(saveExerciseSets).toHaveBeenCalledTimes(2)
      expect(listEntries()).toEqual([])
    })
  })
})
