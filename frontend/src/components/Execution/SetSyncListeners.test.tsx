import { act, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/client'
import { getActiveSession, saveCorrectedSets, saveExerciseSets } from '../../api/sessions'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { listEntries, writeSets } from './setOutbox'
import { SetSync } from './SetSyncListeners'

import { ToastProvider } from '../ui/Toast'

vi.mock('../../api/sessions')

function auth(status: AuthApi['status'], userId = 'ana'): AuthApi {
  return {
    status,
    sessionExpired: false,
    user:
      status === 'authenticated'
        ? {
            id: userId,
            firstName: 'Ana',
            lastName: null,
            email: 'ana@example.com',
            weightUnit: 0,
            defaultRestTimeSeconds: 90,
            trainingLevel: null,
          }
        : null,
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn(),
    updateSettings: vi.fn(),
  }
}

function renderSync(value: AuthApi) {
  return render(
    <AuthContext.Provider value={value}>
      <ToastProvider>
        <SetSync />
      </ToastProvider>
    </AuthContext.Provider>,
  )
}

function store() {
  writeSets({
    owner: 'ana',
    sessionId: 's1',
    exerciseId: 'e1',
    workoutName: 'Push',
    exerciseName: 'Bench Press',
    sets: [{ reps: 8, weightKg: 60 }],
    target: null,
  })
}

describe('SetSync', () => {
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
    vi.clearAllMocks()
    Reflect.deleteProperty(document, 'visibilityState')
  })

  it('sends stored sets when the app starts and the user is signed in', async () => {
    store()

    renderSync(auth('authenticated'))

    await vi.waitFor(() =>
      expect(saveExerciseSets).toHaveBeenCalledWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60 }],
        undefined,
        expect.anything(),
      ),
    )
    expect(listEntries()).toEqual([])
  })

  it('sends nothing while the user is not signed in', async () => {
    store()

    renderSync(auth('anonymous'))
    await act(async () => window.dispatchEvent(new Event('online')))

    expect(saveExerciseSets).not.toHaveBeenCalled()
  })

  it('sends again when the phone reports a connection', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
    store()
    renderSync(auth('authenticated'))
    await vi.waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(1))

    await act(async () => window.dispatchEvent(new Event('online')))

    await vi.waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(2))
    expect(listEntries()).toEqual([])
  })

  it('sends again when the page becomes visible, and not while it is hidden', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
    store()
    renderSync(auth('authenticated'))
    await vi.waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(1))

    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'hidden' })
    await act(async () => document.dispatchEvent(new Event('visibilitychange')))
    expect(saveExerciseSets).toHaveBeenCalledTimes(1)

    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'visible' })
    await act(async () => document.dispatchEvent(new Event('visibilitychange')))

    await vi.waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(2))
  })

  it('tries a refused list again when the connection returns', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(new ApiError(400, 'No'))
    store()
    renderSync(auth('authenticated'))
    await vi.waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(1))

    await act(async () => window.dispatchEvent(new Event('online')))

    await vi.waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(2))
    expect(listEntries()).toEqual([])
  })

  it('stops listening when it is removed', async () => {
    const view = renderSync(auth('authenticated'))
    await act(async () => undefined)
    view.unmount()
    store()

    await act(async () => window.dispatchEvent(new Event('online')))

    expect(saveExerciseSets).not.toHaveBeenCalled()
  })

  it('says that sets were added to the finished workout', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValueOnce(
      new ApiError(409, 'Over', 'BLException_SessionsService_SessionAlreadyFinished'),
    )
    vi.mocked(saveCorrectedSets).mockResolvedValue(undefined)
    store()

    renderSync(auth('authenticated'))

    expect(
      await screen.findByText('1 set from this phone was added to your finished Push workout.'),
    ).toBeInTheDocument()
  })
})
