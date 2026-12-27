import { afterEach, describe, expect, it, vi } from 'vitest'
import { setAccessToken } from './client'
import {
  finishSession,
  getActiveSession,
  getLastSession,
  getPendingRating,
  getTargets,
  saveExerciseSets,
  saveReadiness,
  saveSessionRating,
  startSession,
} from './sessions'

function stubFetch(response: Response) {
  const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(response)
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

describe('sessions api', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    vi.useRealTimers()
  })

  function hangingFetch() {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation(
      (_, init) =>
        new Promise((_resolve, reject) => {
          if (init?.signal?.aborted) {
            reject(init.signal.reason)
          }
          init?.signal?.addEventListener('abort', () => reject(init.signal?.reason))
        }),
    )
    vi.stubGlobal('fetch', fetchMock)
  }

  it.each([
    ['loads the active session', () => getActiveSession()],
    ['loads the last session', () => getLastSession('w1')],
    ['loads the targets', () => getTargets('w1')],
  ])('gives up after 15 seconds when it %s and nothing answers', async (_name, call) => {
    vi.useFakeTimers()
    hangingFetch()
    const result = call().then(
      () => 'answered',
      (error: unknown) => error,
    )

    await vi.advanceTimersByTimeAsync(15_000)

    expect(await result).toMatchObject({ status: 0 })
  })

  it('gives up on starting a session after 15 seconds', async () => {
    const timeout = vi.spyOn(AbortSignal, 'timeout')
    stubFetch(Response.json({ id: 's1' }, { status: 201 }))

    await startSession('w1')

    expect(timeout).toHaveBeenCalledWith(15_000)
    timeout.mockRestore()
  })

  it('passes on a cancel from the caller as a cancel', async () => {
    hangingFetch()
    const controller = new AbortController()
    const result = getActiveSession(controller.signal).catch((error: unknown) => error)

    controller.abort(new DOMException('Cancelled', 'AbortError'))

    expect(await result).toMatchObject({ name: 'AbortError' })
  })

  it('cancels at once when the caller has already cancelled', async () => {
    hangingFetch()
    const controller = new AbortController()
    controller.abort(new DOMException('Cancelled', 'AbortError'))

    expect(await getTargets('w1', controller.signal).catch((error: unknown) => error)).toMatchObject({
      name: 'AbortError',
    })
  })

  it('starts a session', async () => {
    const fetchMock = stubFetch(Response.json({ id: 's1' }, { status: 201 }))

    expect(await startSession('w1')).toEqual({ id: 's1' })
    expect(fetchMock.mock.calls[0][0]).toBe('/api/sessions')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(fetchMock.mock.calls[0][1]?.body).toBe(JSON.stringify({ workoutId: 'w1' }))
  })

  it('loads the active session', async () => {
    const active = { sessionId: 's1', workoutId: 'w1', startedAt: '2026-01-01T10:00:00Z', exercises: [] }
    const fetchMock = stubFetch(Response.json(active))

    expect(await getActiveSession()).toEqual(active)
    expect(fetchMock.mock.calls[0][0]).toBe('/api/sessions/active')
  })

  it('saves the sets of an exercise', async () => {
    const fetchMock = stubFetch(new Response(null, { status: 204 }))

    await saveExerciseSets('s1', 'e1', [{ reps: 8, weightKg: 60 }])

    expect(fetchMock.mock.calls[0][0]).toBe('/api/sessions/s1/exercises/e1/sets')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('PUT')
    expect(fetchMock.mock.calls[0][1]?.body).toBe(JSON.stringify({ sets: [{ reps: 8, weightKg: 60 }] }))
  })

  it('saves the readiness of a session', async () => {
    const fetchMock = stubFetch(new Response(null, { status: 204 }))

    await saveReadiness('s1', 4)

    expect(fetchMock.mock.calls[0][0]).toBe('/api/sessions/s1/readiness')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('PUT')
    expect(fetchMock.mock.calls[0][1]?.body).toBe(JSON.stringify({ readiness: 4 }))
  })

  it.each([
    [[], '/api/sessions/pending-rating'],
    [['s1', 's2'], '/api/sessions/pending-rating?skippedSessionIds=s1&skippedSessionIds=s2'],
  ])('loads the session waiting for a rating, skipping %s', async (skipped, url) => {
    const fetchMock = stubFetch(Response.json({ sessionId: null }))

    expect(await getPendingRating(skipped)).toEqual({ sessionId: null })
    expect(fetchMock.mock.calls[0][0]).toBe(url)
  })

  it.each([
    [undefined, { sessionRpe: 7 }],
    [65, { sessionRpe: 7, durationMinutes: 65 }],
  ])('saves a session rating with the duration %s', async (minutes, body) => {
    const fetchMock = stubFetch(new Response(null, { status: 204 }))

    await saveSessionRating('s1', 7, minutes)

    expect(fetchMock.mock.calls[0][0]).toBe('/api/sessions/s1/rating')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('PUT')
    expect(fetchMock.mock.calls[0][1]?.body).toBe(JSON.stringify(body))
  })

  it('finishes a session', async () => {
    const fetchMock = stubFetch(new Response(null, { status: 204 }))

    await finishSession('s1')

    expect(fetchMock.mock.calls[0][0]).toBe('/api/sessions/s1/finish')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
  })

  it.each([
    ['a set save', () => saveExerciseSets('s1', 'e1', [{ reps: 8, weightKg: 60 }]), 15_000],
    ['finishing', () => finishSession('s1'), 15_000],
    ['a readiness save', () => saveReadiness('s1', 3), 4_000],
  ])('gives up on %s that gets no answer', async (_, call, limit) => {
    const controller = new AbortController()
    const timeout = vi.spyOn(AbortSignal, 'timeout').mockReturnValue(controller.signal)
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof fetch>(
        (_input, init) =>
          new Promise((_resolve, reject) => {
            init?.signal?.addEventListener('abort', () => reject(new DOMException('timed out', 'TimeoutError')))
          }),
      ),
    )

    const request = call()
    controller.abort()

    await expect(request).rejects.toMatchObject({ status: 0 })
    expect(timeout).toHaveBeenCalledExactlyOnceWith(limit)
    timeout.mockRestore()
  })

  it('gives up on a set save while the token refresh gets no answer', async () => {
    const controller = new AbortController()
    const timeout = vi.spyOn(AbortSignal, 'timeout').mockReturnValue(controller.signal)
    const fetchMock = vi.fn<typeof fetch>((input) =>
      input === '/api/auth/refresh'
        ? new Promise<Response>(() => undefined)
        : Promise.resolve(new Response(null, { status: 401 })),
    )
    vi.stubGlobal('fetch', fetchMock)
    setAccessToken('expired')

    const request = saveExerciseSets('s1', 'e1', [{ reps: 8, weightKg: 60 }])
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
    controller.abort()

    await expect(request).rejects.toMatchObject({ status: 0 })
    setAccessToken(null)
    timeout.mockRestore()
  })

  it('loads the last session of a workout', async () => {
    const last = { sessionId: null, startedAt: null, durationSeconds: null, exercises: [] }
    const fetchMock = stubFetch(Response.json(last))

    expect(await getLastSession('w1')).toEqual(last)
    expect(fetchMock.mock.calls[0][0]).toBe('/api/workouts/w1/last-session')
  })
})
