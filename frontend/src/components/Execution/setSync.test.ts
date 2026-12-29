import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/client'
import {
  getActiveSession,
  recoverSession,
  saveCorrectedSets,
  saveExerciseSets,
  type SessionSetEntry,
} from '../../api/sessions'
import { getSessionDetail } from '../../api/sessionHistory'
import {
  adoptTheirs,
  entriesForSession,
  keepMine,
  listEntries,
  markEntry,
  parseSummaryKey,
  readEntry,
  rememberConfirmed,
  retryRefused,
  summaryKey,
  writeSets,
  type OutboxWrite,
} from './setOutbox'
import { configureSetSync, flushSets, onLateSets, onSessionOver, reconcile } from './setSync'

vi.mock('../../api/sessions')
vi.mock('../../api/sessionHistory')

const SET: SessionSetEntry = { reps: 8, weightKg: 60 }

const SECOND: SessionSetEntry = { reps: 7, weightKg: 60 }
const OTHER: SessionSetEntry = { reps: 5, weightKg: 80 }
const SETS_CHANGED = 'BLException_SessionsService_SetsChanged'

function activeWith(sets: SessionSetEntry[]) {
  return {
    sessionId: 's1',
    workoutId: 'w1',
    startedAt: '2026-12-26T10:00:00Z',
    readiness: null,
    exercises: [{ exerciseId: 'e1', sets: sets.map((set, index) => ({ setNumber: index + 1, ...set })) }],
  }
}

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
    vi.mocked(saveCorrectedSets).mockResolvedValue(undefined)
    vi.mocked(recoverSession).mockResolvedValue(undefined)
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

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET], undefined, expect.anything())
    expect(listEntries()).toEqual([])
  })

  it('sends the served target with the list', async () => {
    configureSetSync(true, 'ana')
    const target = { weightKg: 60, reps: 8, reason: 'IncreaseWeight' as const }
    write({ target })

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET], target, expect.anything())
  })

  it('sends an empty list, so an undone set cannot stay on the server', async () => {
    configureSetSync(true, 'ana')
    write({ sets: [] })

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [], undefined, expect.anything())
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

  it('sends the list the phone believes the server has as previousSets', async () => {
    configureSetSync(true, 'ana')
    rememberConfirmed('s1', 'e1', [SET])
    write({ sets: [SET, SECOND] })

    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET, SECOND], undefined, [SET])
  })

  it('adds the sets to the finished workout when it was ended elsewhere, and says so', async () => {
    configureSetSync(true, 'ana')
    const heard = vi.fn()
    const late = vi.fn()
    onSessionOver(heard)
    onLateSets(late)
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(
      new ApiError(409, 'Over', 'BLException_SessionsService_SessionAlreadyFinished'),
    )
    write()

    await flushSets()

    expect(heard).toHaveBeenCalledWith('s1')
    expect(saveCorrectedSets).toHaveBeenCalledWith('s1', 'e1', [SET], [])
    expect(late).toHaveBeenCalledWith('Push', 1)
    expect(listEntries()).toEqual([])
  })

  it('keeps the sets of a workout that no longer exists and does not try them again', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(
      new ApiError(404, 'Gone', 'BLException_SessionsService_SessionNotFound'),
    )
    write()

    await flushSets()
    retryRefused()
    await flushSets()

    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'refused', gone: true })
  })

  it('sends the list again on top of what the server has when that was an earlier answer that got lost', async () => {
    configureSetSync(true, 'ana')
    rememberConfirmed('s1', 'e1', [])
    vi.mocked(saveExerciseSets)
      .mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
      .mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    write({ sets: [SET] })
    await flushSets()
    write({ sets: [] })
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([SET]))

    await flushSets()

    expect(saveExerciseSets).toHaveBeenLastCalledWith('s1', 'e1', [], undefined, [SET])
    expect(listEntries()).toEqual([])
  })

  it('takes the server list and drops the entry when the other device logged more sets', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([SET, SECOND]))
    const heard = vi.fn()
    window.addEventListener('gymrat:server-sets', heard)
    write()

    await flushSets()
    window.removeEventListener('gymrat:server-sets', heard)

    expect(listEntries()).toEqual([])
    expect(heard).toHaveBeenCalled()
    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
  })

  it('keeps both lists and waits for a decision when two devices logged different sets', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([OTHER]))
    write()

    await flushSets()

    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'conflict', sets: [SET], theirs: [OTHER] })
    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
    await flushSets()
    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
  })

  it('sends the sets of this phone on top of the other list when asked to keep them', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([OTHER]))
    write()
    await flushSets()

    keepMine('s1', 'e1')
    await flushSets()

    expect(saveExerciseSets).toHaveBeenLastCalledWith('s1', 'e1', [SET], undefined, [OTHER])
    expect(listEntries()).toEqual([])
  })

  it('drops the sets of this phone and takes the other list when asked to', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([OTHER]))
    write()
    await flushSets()

    expect(adoptTheirs('s1', 'e1')).toEqual([OTHER])
    expect(listEntries()).toEqual([])
  })

  it('reads a finished workout when the late sets were based on old sets', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(
      new ApiError(409, 'Over', 'BLException_SessionsService_SessionAlreadyFinished'),
    )
    vi.mocked(saveCorrectedSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getSessionDetail).mockResolvedValue({
      id: 's1',
      workoutName: 'Push',
      startedAt: '2026-12-26T10:00:00Z',
      durationSeconds: 3000,
      exercises: [{ exerciseId: 'e1', exerciseName: 'Bench Press', sets: [{ setNumber: 1, reps: 8, weightKg: 60 }] }],
    })
    write({ sets: [SET, SECOND] })

    await flushSets()

    expect(saveCorrectedSets).toHaveBeenLastCalledWith('s1', 'e1', [SET, SECOND], [SET])
    expect(listEntries()).toEqual([])
  })

  describe('a workout that no longer exists', () => {
    const recoverable = { workoutId: 'w1', startedAt: '2026-12-26T10:00:00Z' }

    function missing() {
      vi.mocked(saveExerciseSets).mockRejectedValue(
        new ApiError(404, 'Gone', 'BLException_SessionsService_SessionNotFound'),
      )
    }

    it('saves the sets of every exercise of it as a finished workout in one request', async () => {
      configureSetSync(true, 'ana')
      const late = vi.fn()
      onLateSets(late)
      missing()
      write({ ...recoverable })
      write({ exerciseId: 'e2', exerciseName: 'Fly', sets: [SET, SECOND], ...recoverable })

      await flushSets()

      expect(recoverSession).toHaveBeenCalledTimes(1)
      expect(recoverSession).toHaveBeenCalledWith('s1', 'w1', 'Push', '2026-12-26T10:00:00Z', [
        { exerciseId: 'e1', sets: [SET] },
        { exerciseId: 'e2', sets: [SET, SECOND] },
      ])
      expect(listEntries()).toEqual([])
      expect(late).toHaveBeenCalledWith('Push', 3)
    })

    it('sends only the waiting exercises and leaves one refused for its own reason in the card', async () => {
      configureSetSync(true, 'ana')
      missing()
      write({ ...recoverable })
      const refused = write({ exerciseId: 'e2', exerciseName: 'Fly', ...recoverable })
      markEntry('s1', 'e2', refused.change, 'refused', 'This exercise was removed.')

      await flushSets()

      expect(recoverSession).toHaveBeenCalledWith('s1', 'w1', 'Push', '2026-12-26T10:00:00Z', [
        { exerciseId: 'e1', sets: [SET] },
      ])
      expect(readEntry('s1', 'e2')).toMatchObject({ state: 'refused', message: 'This exercise was removed.' })
      expect(readEntry('s1', 'e2')?.gone).toBeUndefined()
    })

    it('adds the sets to the workout that already exists when the server says the sets changed', async () => {
      configureSetSync(true, 'ana')
      missing()
      vi.mocked(recoverSession).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
      write({ ...recoverable })

      await flushSets()

      expect(saveCorrectedSets).toHaveBeenCalledWith('s1', 'e1', [SET], [])
      expect(listEntries()).toEqual([])
    })

    it('keeps the sets with the reason when the server refuses to recover them', async () => {
      configureSetSync(true, 'ana')
      missing()
      vi.mocked(recoverSession).mockRejectedValue(
        new ApiError(400, 'Too old', 'BLException_SessionsService_RecoveredSessionOutOfRange'),
      )
      write({ ...recoverable })

      await flushSets()

      expect(readEntry('s1', 'e1')).toMatchObject({ state: 'refused', gone: true, message: 'Too old' })
    })

    it('tries again later when the connection fails', async () => {
      configureSetSync(true, 'ana')
      missing()
      vi.mocked(recoverSession).mockRejectedValue(new ApiError(0, 'Network request failed'))
      write({ ...recoverable })

      await flushSets()

      expect(readEntry('s1', 'e1')).toMatchObject({ state: 'waiting' })
    })

    it('keeps the sets in the card when the start of the workout is not known', async () => {
      configureSetSync(true, 'ana')
      missing()
      write()

      await flushSets()

      expect(recoverSession).not.toHaveBeenCalled()
      expect(readEntry('s1', 'e1')).toMatchObject({ gone: true })
    })
  })

  it('stops after three sends in one flush and tries again later', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValue(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([SET]))
    rememberConfirmed('s1', 'e1', [OTHER])
    write({ sets: [SET, SECOND] })

    await flushSets()

    expect(vi.mocked(saveExerciseSets).mock.calls.length).toBeLessThanOrEqual(3)
    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'waiting' })
    expect(parseSummaryKey(summaryKey('s1', 'ana')).trouble).toBe(true)
  })

  it('asks when this phone removed all sets and the other device has some', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([OTHER]))
    write({ sets: [] })

    await flushSets()

    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'conflict', theirs: [OTHER] })
  })

  it('asks when the other device removed all sets and this phone has some', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockResolvedValue(activeWith([]))
    write()

    await flushSets()

    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'conflict', theirs: [] })
  })

  it('refuses the entry when reading the server list is refused for good', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockRejectedValue(new ApiError(403, 'Forbidden'))
    write()

    await flushSets()

    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'refused' })
  })

  it('keeps the sets as gone when reading the workout finds it deleted', async () => {
    configureSetSync(true, 'ana')
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'Changed', SETS_CHANGED))
    vi.mocked(getActiveSession).mockRejectedValue(
      new ApiError(404, 'Gone', 'BLException_SessionsService_SessionNotFound'),
    )
    write()

    await flushSets()

    expect(readEntry('s1', 'e1')).toMatchObject({ state: 'refused', gone: true })
  })

  describe('reconcile', () => {
    it('sends again when the server list is one this phone sent', () => {
      expect(reconcile([SET], [SECOND], [[SECOND]])).toBe('resend')
    })

    it('sends again when this phone list starts with the server list', () => {
      expect(reconcile([SET, SECOND], [SET], [])).toBe('resend')
    })

    it('takes the server list when it starts with this phone list', () => {
      expect(reconcile([SET], [SET, SECOND], [])).toBe('adopt')
    })

    it('asks when either list is empty and they differ', () => {
      expect(reconcile([], [SET], [])).toBe('conflict')
      expect(reconcile([SET], [], [])).toBe('conflict')
    })

    it('asks when the lists differ', () => {
      expect(reconcile([SET], [OTHER], [])).toBe('conflict')
    })

    it('treats a missing and a null reps in reserve as equal', () => {
      expect(reconcile([{ ...SET, repsInReserve: null }], [SET, SECOND], [])).toBe('adopt')
    })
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
    expect(saveExerciseSets).toHaveBeenLastCalledWith(
      's1',
      'e1',
      [SET, { reps: 7, weightKg: 60 }],
      undefined,
      expect.anything(),
    )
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

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET], undefined, expect.anything())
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

      expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [SET], undefined, expect.anything())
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
