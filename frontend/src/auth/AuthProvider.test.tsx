import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { login, logout, register, WeightUnit } from '../api/auth'
import { ApiError, apiClient, setAccessToken } from '../api/client'
import { getUserProfile, type UserProfile } from '../api/users'
import { LoginAfterRegisterError, useAuth } from './AuthContext'
import { AuthProvider } from './AuthProvider'
import { hasSessionHint, markSessionActive } from './sessionHint'

vi.mock('../api/auth', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api/auth')>()),
  login: vi.fn(),
  logout: vi.fn(),
  register: vi.fn(),
}))
vi.mock('../api/users')

const PROFILE: UserProfile = {
  id: 'u1',
  firstName: 'Rafael',
  lastName: null,
  email: 'rafael@example.com',
  weightUnit: WeightUnit.Kilograms,
  defaultRestTimeSeconds: 90,
  trainingLevel: null,
}
const FUTURE = '2999-01-01T00:00:00Z'
const HINT_KEY = 'gymrat.signedIn'

function stubRefresh(response: () => Response | Promise<Response>) {
  const fetchMock = vi.fn<typeof fetch>().mockImplementation(() => Promise.resolve(response()))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

function refreshed(accessToken = 'refreshed-token') {
  return Response.json({ accessToken, expiresAt: FUTURE })
}

function invalidRefreshToken() {
  return Response.json(
    { code: 'BLException_AuthService_InvalidRefreshToken', message: 'The session has expired.' },
    { status: 400 },
  )
}

function Probe() {
  const auth = useAuth()
  return (
    <>
      <p>status:{auth.status}</p>
      <p>user:{auth.user?.firstName ?? 'none'}</p>
      <button onClick={() => auth.login('rafael@example.com', 'secret').catch(() => undefined)}>login</button>
      <button
        onClick={() =>
          auth
            .register({
              email: 'rafael@example.com',
              password: 'secret123',
              firstName: 'Rafael',
              lastName: null,
              weightUnit: WeightUnit.Kilograms,
            })
            .catch(() => undefined)
        }
      >
        register
      </button>
      <button onClick={auth.logout}>logout</button>
    </>
  )
}

function renderProvider() {
  return render(
    <AuthProvider>
      <Probe />
    </AuthProvider>,
  )
}

describe('AuthProvider', () => {
  beforeEach(() => {
    vi.mocked(getUserProfile).mockResolvedValue(PROFILE)
    vi.mocked(login).mockResolvedValue({ accessToken: 'token-1', expiresAt: FUTURE })
    vi.mocked(register).mockResolvedValue(undefined)
    vi.mocked(logout).mockResolvedValue(undefined)
  })

  afterEach(() => {
    vi.useRealTimers()
    localStorage.clear()
    setAccessToken(null)
    vi.resetAllMocks()
    vi.unstubAllGlobals()
  })

  it('starts anonymous without a stored session', () => {
    renderProvider()

    expect(screen.getByText('status:anonymous')).toBeInTheDocument()
    expect(getUserProfile).not.toHaveBeenCalled()
  })

  it('restores the session from the refresh cookie and loads the profile', async () => {
    markSessionActive()
    const fetchMock = stubRefresh(() => refreshed())

    renderProvider()
    expect(screen.getByText('status:loading')).toBeInTheDocument()

    expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
    expect(screen.getByText('user:Rafael')).toBeInTheDocument()
    expect(fetchMock.mock.calls[0][0]).toBe('/api/auth/refresh')
    expect(fetchMock.mock.calls[0][1]).toMatchObject({ method: 'POST', credentials: 'include' })
    await apiClient.get('/api/things')
    expect(new Headers(fetchMock.mock.calls[1][1]?.headers).get('Authorization')).toBe('Bearer refreshed-token')
  })

  it('shares one refresh between two mounts that start together', async () => {
    markSessionActive()
    const fetchMock = stubRefresh(() => refreshed())

    renderProvider()
    renderProvider()

    await waitFor(() => expect(screen.getAllByText('status:authenticated')).toHaveLength(2))
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('restores the session when only the server cookie is left', async () => {
    document.cookie = 'gymrat_session=1; path=/'
    stubRefresh(() => refreshed())

    renderProvider()

    expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
    document.cookie = 'gymrat_session=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT'
  })

  it('does not call the server when no session was ever started', () => {
    const fetchMock = stubRefresh(() => refreshed())

    renderProvider()

    expect(screen.getByText('status:anonymous')).toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('ends the session when the refresh cookie is rejected', async () => {
    markSessionActive()
    stubRefresh(() => invalidRefreshToken())

    renderProvider()

    expect(await screen.findByText('status:anonymous')).toBeInTheDocument()
    expect(hasSessionHint()).toBe(false)
    expect(getUserProfile).not.toHaveBeenCalled()
  })

  it('shows a retry screen instead of the app when the server cannot be reached to refresh', async () => {
    markSessionActive()
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockRejectedValue(new TypeError('offline')))

    renderProvider()

    expect(await screen.findByRole('heading', { name: 'Could not reach the server' })).toBeInTheDocument()
    expect(screen.queryByText(/^status:/)).not.toBeInTheDocument()
    expect(hasSessionHint()).toBe(true)
    expect(getUserProfile).not.toHaveBeenCalled()
  })

  it('tries again when the person asks to', async () => {
    markSessionActive()
    let online = false
    stubRefresh(() => {
      if (!online) {
        throw new TypeError('offline')
      }
      return refreshed()
    })
    renderProvider()
    await screen.findByRole('button', { name: 'Try again' })
    online = true

    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
  })

  it('tries again by itself after 2 seconds, then 5 and 10, then every 30', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    markSessionActive()
    const fetchMock = vi.fn<typeof fetch>().mockRejectedValue(new TypeError('offline'))
    vi.stubGlobal('fetch', fetchMock)
    renderProvider()
    await screen.findByRole('button', { name: 'Try again' })
    expect(fetchMock).toHaveBeenCalledTimes(1)

    for (const [delay, calls] of [
      [2_000, 2],
      [5_000, 3],
      [10_000, 4],
      [30_000, 5],
      [30_000, 6],
    ] as const) {
      await act(() => vi.advanceTimersByTimeAsync(delay))
      await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(calls))
    }
  })

  it('does not spend a waiting time while the page is hidden, and tries again when it is shown', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    markSessionActive()
    const fetchMock = vi.fn<typeof fetch>().mockRejectedValue(new TypeError('offline'))
    vi.stubGlobal('fetch', fetchMock)
    const visibility = vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden')
    renderProvider()
    await screen.findByRole('button', { name: 'Try again' })

    await act(() => vi.advanceTimersByTimeAsync(60_000))
    expect(fetchMock).toHaveBeenCalledTimes(1)
    visibility.mockReturnValue('visible')
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
    visibility.mockRestore()
  })

  it('keeps the retry screen on show while an automatic retry is running', async () => {
    markSessionActive()
    let release: (value: Response) => void = () => undefined
    let calls = 0
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof fetch>().mockImplementation(() => {
        calls += 1
        if (calls === 1) {
          return Promise.reject(new TypeError('offline'))
        }
        return new Promise<Response>((resolve) => {
          release = resolve
        })
      }),
    )
    renderProvider()
    await screen.findByRole('button', { name: 'Try again' })

    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('button', { name: 'Trying again…' })).toBeDisabled()
    expect(screen.getByRole('heading', { name: 'Could not reach the server' })).toBeInTheDocument()
    release(new Response(null, { status: 401 }))
  })

  it('tries again as soon as an attempt ends when the browser came back online during it', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    markSessionActive()
    let rejectSecond: (reason: Error) => void = () => undefined
    let calls = 0
    const fetchMock = vi.fn<typeof fetch>().mockImplementation(() => {
      calls += 1
      if (calls === 1) {
        return Promise.reject(new TypeError('offline'))
      }
      if (calls === 2) {
        return new Promise<Response>((_resolve, reject) => {
          rejectSecond = reject
        })
      }
      return Promise.resolve(refreshed())
    })
    vi.stubGlobal('fetch', fetchMock)
    renderProvider()
    await screen.findByRole('button', { name: 'Try again' })
    await act(() => vi.advanceTimersByTimeAsync(2_000))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))

    act(() => {
      window.dispatchEvent(new Event('online'))
    })
    await act(async () => {
      rejectSecond(new TypeError('offline'))
    })

    expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledTimes(3)
  })

  it('tries again at once when the browser comes back online', async () => {
    markSessionActive()
    let online = false
    stubRefresh(() => {
      if (!online) {
        throw new TypeError('offline')
      }
      return refreshed()
    })
    renderProvider()
    await screen.findByRole('button', { name: 'Try again' })
    online = true

    act(() => {
      window.dispatchEvent(new Event('online'))
    })

    expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
  })

  it('ends the session when the profile is refused after a refresh', async () => {
    markSessionActive()
    stubRefresh(() => refreshed())
    vi.mocked(getUserProfile).mockRejectedValue(new ApiError(401, 'Unauthorized'))

    renderProvider()

    expect(await screen.findByText('status:anonymous')).toBeInTheDocument()
    expect(hasSessionHint()).toBe(false)
  })

  it('keeps the session hint when the profile cannot be loaded for another reason', async () => {
    markSessionActive()
    stubRefresh(() => refreshed())
    vi.mocked(getUserProfile).mockRejectedValue(new ApiError(0, 'Network request failed'))

    renderProvider()

    expect(await screen.findByRole('heading', { name: 'Could not reach the server' })).toBeInTheDocument()
    expect(hasSessionHint()).toBe(true)
  })

  it('ignores a refresh that finishes after unmounting', async () => {
    markSessionActive()
    let finish: (response: Response) => void = () => undefined
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof fetch>().mockReturnValue(new Promise<Response>((resolve) => (finish = resolve))),
    )

    const { unmount } = renderProvider()
    unmount()
    await act(async () => finish(refreshed()))

    expect(getUserProfile).not.toHaveBeenCalled()
    expect(hasSessionHint()).toBe(true)
  })

  it('ignores a profile response that arrives after unmounting', async () => {
    markSessionActive()
    stubRefresh(() => refreshed())
    vi.mocked(getUserProfile).mockImplementation(
      (signal) =>
        new Promise((_resolve, reject) => {
          signal?.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')))
        }),
    )

    const { unmount } = renderProvider()
    await waitFor(() => expect(getUserProfile).toHaveBeenCalled())
    unmount()

    await act(async () => {})
    expect(hasSessionHint()).toBe(true)
  })

  it('logs in, loads the profile and remembers only that a session exists', async () => {
    renderProvider()

    await userEvent.click(screen.getByRole('button', { name: 'login' }))

    expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
    expect(login).toHaveBeenCalledWith({ email: 'rafael@example.com', password: 'secret' })
    expect(localStorage.getItem(HINT_KEY)).toBe('u1')
    expect(JSON.stringify(Object.entries(localStorage))).not.toContain('token-1')
  })

  it('stays anonymous and stores nothing when the profile fails after login', async () => {
    vi.mocked(getUserProfile).mockRejectedValue(new ApiError(500, 'boom'))
    renderProvider()

    await userEvent.click(screen.getByRole('button', { name: 'login' }))

    await waitFor(() => expect(getUserProfile).toHaveBeenCalled())
    expect(screen.getByText('status:anonymous')).toBeInTheDocument()
    expect(localStorage.getItem(HINT_KEY)).toBeNull()
    expect(logout).toHaveBeenCalledTimes(1)
  })

  it('registers and then logs in with the same credentials', async () => {
    renderProvider()

    await userEvent.click(screen.getByRole('button', { name: 'register' }))

    expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
    expect(register).toHaveBeenCalledWith(expect.objectContaining({ email: 'rafael@example.com', weightUnit: 0 }))
    expect(login).toHaveBeenCalledWith({ email: 'rafael@example.com', password: 'secret123' })
  })

  it('reports a created account whose follow-up login failed', async () => {
    vi.mocked(login).mockRejectedValue(new ApiError(0, 'Network request failed'))
    let failure: unknown
    function Registrar() {
      const auth = useAuth()
      return (
        <button
          onClick={() =>
            auth
              .register({
                email: 'rafael@example.com',
                password: 'secret123',
                firstName: 'Rafael',
                lastName: null,
                weightUnit: WeightUnit.Kilograms,
              })
              .catch((error: unknown) => {
                failure = error
              })
          }
        >
          go
        </button>
      )
    }
    render(
      <AuthProvider>
        <Registrar />
        <Probe />
      </AuthProvider>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'go' }))

    await waitFor(() => expect(failure).toBeInstanceOf(LoginAfterRegisterError))
    expect(screen.getByText('status:anonymous')).toBeInTheDocument()
  })

  it('logs out, revokes the refresh token and forgets the session', async () => {
    renderProvider()
    await userEvent.click(screen.getByRole('button', { name: 'login' }))
    await screen.findByText('status:authenticated')

    await userEvent.click(screen.getByRole('button', { name: 'logout' }))

    expect(screen.getByText('status:anonymous')).toBeInTheDocument()
    expect(screen.getByText('user:none')).toBeInTheDocument()
    expect(localStorage.getItem(HINT_KEY)).toBeNull()
    expect(logout).toHaveBeenCalledTimes(1)
  })

  it('logs out locally even when the server cannot be reached', async () => {
    vi.mocked(logout).mockRejectedValue(new ApiError(0, 'Network request failed'))
    renderProvider()
    await userEvent.click(screen.getByRole('button', { name: 'login' }))
    await screen.findByText('status:authenticated')

    await userEvent.click(screen.getByRole('button', { name: 'logout' }))

    expect(screen.getByText('status:anonymous')).toBeInTheDocument()
    expect(localStorage.getItem(HINT_KEY)).toBeNull()
  })

  describe('with several tabs', () => {
    let assign: ReturnType<typeof vi.fn>
    const original = window.location

    beforeEach(() => {
      assign = vi.fn()
      Object.defineProperty(window, 'location', { configurable: true, value: { href: original.href, assign } })
    })

    afterEach(() => {
      Object.defineProperty(window, 'location', { configurable: true, value: original })
    })

    function storageEvent(newValue: string | null) {
      act(() => {
        window.dispatchEvent(new StorageEvent('storage', { key: HINT_KEY, newValue }))
      })
    }

    it('ends the session here when another tab removes the flag', async () => {
      renderProvider()
      await userEvent.click(screen.getByRole('button', { name: 'login' }))
      await screen.findByText('status:authenticated')

      storageEvent(null)

      expect(await screen.findByText('status:anonymous')).toBeInTheDocument()
      expect(assign).not.toHaveBeenCalled()
    })

    it('reloads the app when another tab signs in as someone else', async () => {
      renderProvider()
      await userEvent.click(screen.getByRole('button', { name: 'login' }))
      await screen.findByText('status:authenticated')

      storageEvent('someone-else')

      expect(assign).toHaveBeenCalledWith('/')
    })

    it('stays when another tab writes the same user or the old flag', async () => {
      renderProvider()
      await userEvent.click(screen.getByRole('button', { name: 'login' }))
      await screen.findByText('status:authenticated')

      storageEvent('u1')
      storageEvent('1')

      expect(assign).not.toHaveBeenCalled()
      expect(screen.getByText('status:authenticated')).toBeInTheDocument()
    })

    it('ignores storage changes of other keys', async () => {
      markSessionActive('u1')
      stubRefresh(() => refreshed())
      renderProvider()
      await screen.findByText('status:authenticated')

      act(() => {
        window.dispatchEvent(new StorageEvent('storage', { key: 'unrelated', newValue: 'x' }))
      })

      expect(assign).not.toHaveBeenCalled()
    })
  })

  describe('when the logout cannot be delivered', () => {
    it('keeps a marker, then sends the logout again on the next start before anything else', async () => {
      vi.mocked(logout).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
      const first = renderProvider()
      await userEvent.click(screen.getByRole('button', { name: 'login' }))
      await screen.findByText('status:authenticated')
      await userEvent.click(screen.getByRole('button', { name: 'logout' }))
      await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))
      expect(localStorage.getItem('gymrat.logoutPending')).toBe('1')
      first.unmount()
      const fetchMock = stubRefresh(() => refreshed())

      renderProvider()

      expect(screen.getByText('status:anonymous')).toBeInTheDocument()
      await waitFor(() => expect(logout).toHaveBeenCalledTimes(2))
      await waitFor(() => expect(localStorage.getItem('gymrat.logoutPending')).toBeNull())
      expect(fetchMock).not.toHaveBeenCalled()
    })

    it('sends it again when the browser comes back online', async () => {
      vi.mocked(logout).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
      renderProvider()
      await userEvent.click(screen.getByRole('button', { name: 'login' }))
      await screen.findByText('status:authenticated')
      await userEvent.click(screen.getByRole('button', { name: 'logout' }))
      await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))

      act(() => {
        window.dispatchEvent(new Event('online'))
      })

      await waitFor(() => expect(logout).toHaveBeenCalledTimes(2))
      expect(localStorage.getItem('gymrat.logoutPending')).toBeNull()
    })

    it('finishes the late logout before a new login, and drops the marker if it still fails', async () => {
      localStorage.setItem('gymrat.logoutPending', '1')
      vi.mocked(logout).mockRejectedValue(new ApiError(0, 'Network request failed'))
      renderProvider()
      await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))

      await userEvent.click(screen.getByRole('button', { name: 'login' }))

      expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
      expect(login).toHaveBeenCalledTimes(1)
      expect(localStorage.getItem('gymrat.logoutPending')).toBeNull()
      expect(vi.mocked(logout).mock.invocationCallOrder[0]).toBeLessThan(vi.mocked(login).mock.invocationCallOrder[0])
    })

    it('gives up on a logout that never answers after 10 seconds, keeps the marker and lets the login go on', async () => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
      localStorage.setItem('gymrat.logoutPending', '1')
      vi.mocked(logout).mockImplementation(
        (signal?: AbortSignal) =>
          new Promise<void>((_resolve, reject) => {
            signal?.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')))
          }),
      )
      renderProvider()
      await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))

      await userEvent
        .setup({ advanceTimers: vi.advanceTimersByTime })
        .click(screen.getByRole('button', { name: 'login' }))
      await act(() => vi.advanceTimersByTimeAsync(10_000))

      expect(await screen.findByText('status:authenticated')).toBeInTheDocument()
      expect(login).toHaveBeenCalledTimes(1)
    })

    it('keeps the marker again when the login that came after a failed logout fails too', async () => {
      localStorage.setItem('gymrat.logoutPending', '1')
      vi.mocked(logout).mockRejectedValue(new ApiError(0, 'Network request failed'))
      vi.mocked(login).mockRejectedValue(new ApiError(0, 'Network request failed'))
      renderProvider()
      await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))

      await userEvent.click(screen.getByRole('button', { name: 'login' }))

      await waitFor(() => expect(login).toHaveBeenCalledTimes(1))
      await waitFor(() => expect(localStorage.getItem('gymrat.logoutPending')).toBe('1'))
      expect(screen.getByText('status:anonymous')).toBeInTheDocument()
    })

    it.each([408, 429])(
      'keeps the marker when the server answers %i, because the logout was not delivered',
      async (status) => {
        vi.mocked(logout).mockRejectedValueOnce(new ApiError(status, 'try later'))
        renderProvider()
        await userEvent.click(screen.getByRole('button', { name: 'login' }))
        await screen.findByText('status:authenticated')

        await userEvent.click(screen.getByRole('button', { name: 'logout' }))

        await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))
        expect(localStorage.getItem('gymrat.logoutPending')).toBe('1')
      },
    )

    it('does not keep the marker when the server answers with a refusal', async () => {
      vi.mocked(logout).mockRejectedValueOnce(new ApiError(400, 'Origin not allowed'))
      renderProvider()
      await userEvent.click(screen.getByRole('button', { name: 'login' }))
      await screen.findByText('status:authenticated')

      await userEvent.click(screen.getByRole('button', { name: 'logout' }))

      await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))
      await waitFor(() => expect(localStorage.getItem('gymrat.logoutPending')).toBeNull())
    })
  })

  it('refuses to be used outside a provider', () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)

    expect(() => render(<Probe />)).toThrow('useAuth must be used inside an AuthProvider')
  })
})
