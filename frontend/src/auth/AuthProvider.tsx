import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import {
  login as loginRequest,
  logout as logoutRequest,
  register as registerRequest,
  type RegisterRequest,
} from '../api/auth'
import { ApiError, refreshSession, setAccessToken, setUnauthorizedHandler, setUserChangedHandler } from '../api/client'
import { getUserProfile, updateUserSettings, type UserProfile, type UserSettings } from '../api/users'
import { AuthContext, LoginAfterRegisterError, type AuthApi, type AuthStatus } from './AuthContext'
import { ServerUnreachable } from './ServerUnreachable'
import { flushPendingLogout } from './pendingLogout'
import {
  SESSION_HINT_KEY,
  clearLogoutPending,
  clearSessionHint,
  hasLogoutPending,
  hasSessionHint,
  isLegacyHintValue,
  markLogoutPending,
  markSessionActive,
} from './sessionHint'

const RETRY_DELAYS_MS = [2_000, 5_000, 10_000, 30_000]

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<AuthStatus>(() =>
    !hasLogoutPending() && hasSessionHint() ? 'loading' : 'anonymous',
  )
  const [user, setUser] = useState<UserProfile | null>(null)
  const [sessionExpired, setSessionExpired] = useState(false)
  const attempts = useRef(0)
  const [recovering, setRecovering] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const statusRef = useRef(status)
  const onlinePending = useRef(false)

  const updateStatus = useCallback((next: AuthStatus) => {
    statusRef.current = next
    if (next === 'authenticated' || next === 'anonymous') {
      onlinePending.current = false
    }
    setStatus(next)
  }, [])

  const endSession = useCallback(() => {
    setRecovering(false)
    clearSessionHint()
    setAccessToken(null)
    setUser(null)
    updateStatus('anonymous')
  }, [updateStatus])

  useEffect(() => {
    setUnauthorizedHandler(() => {
      endSession()
      setSessionExpired(true)
    })
    return () => setUnauthorizedHandler(null)
  }, [endSession])

  useEffect(() => {
    if (status !== 'loading') {
      return
    }
    const controller = new AbortController()

    function failed() {
      if (onlinePending.current) {
        onlinePending.current = false
        setAttempt((current) => current + 1)
        return
      }
      updateStatus('unreachable')
    }

    async function restore() {
      const outcome = await refreshSession()
      if (controller.signal.aborted) {
        return
      }
      if (outcome === 'rejected') {
        endSession()
        return
      }
      if (outcome === 'unavailable') {
        failed()
        return
      }
      try {
        const profile = await getUserProfile(controller.signal)
        setUser(profile)
        markSessionActive(profile.id)
        setRecovering(false)
        updateStatus('authenticated')
      } catch (error) {
        if (controller.signal.aborted) {
          return
        }
        if (error instanceof ApiError && (error.status === 401 || error.status === 403)) {
          endSession()
        } else {
          setAccessToken(null)
          failed()
        }
      }
    }

    void restore()
    return () => controller.abort()
  }, [status, attempt, endSession, updateStatus])

  const userId = user?.id ?? null

  useEffect(() => {
    setUserChangedHandler(() => window.location.assign('/'))
    return () => setUserChangedHandler(null)
  }, [])

  useEffect(() => {
    void flushPendingLogout()
    const flush = () => void flushPendingLogout()
    window.addEventListener('online', flush)
    return () => window.removeEventListener('online', flush)
  }, [])

  useEffect(() => {
    const onStorage = (event: StorageEvent) => {
      if (event.key !== null && event.key !== SESSION_HINT_KEY) {
        return
      }
      if (!event.newValue) {
        endSession()
        return
      }
      if (userId && !isLegacyHintValue(event.newValue) && event.newValue !== userId) {
        window.location.assign('/')
      }
    }
    window.addEventListener('storage', onStorage)
    return () => window.removeEventListener('storage', onStorage)
  }, [userId, endSession])

  const retry = useCallback(() => {
    setRecovering(true)
    if (statusRef.current === 'unreachable') {
      updateStatus('loading')
    }
  }, [updateStatus])

  useEffect(() => {
    const onOnline = () => {
      if (statusRef.current === 'unreachable') {
        retry()
      } else if (statusRef.current === 'loading') {
        onlinePending.current = true
      }
    }
    window.addEventListener('online', onOnline)
    return () => window.removeEventListener('online', onOnline)
  }, [retry])

  useEffect(() => {
    if (status === 'authenticated' || status === 'anonymous') {
      attempts.current = 0
    }
    if (status !== 'unreachable') {
      return
    }
    let timer: ReturnType<typeof setTimeout>
    const attemptNow = () => {
      attempts.current += 1
      retry()
    }
    const onVisible = () => {
      if (document.visibilityState === 'visible') {
        clearTimeout(timer)
        attemptNow()
      }
    }
    const delay = RETRY_DELAYS_MS[Math.min(attempts.current, RETRY_DELAYS_MS.length - 1)]
    timer = setTimeout(() => {
      if (document.visibilityState === 'visible') {
        attemptNow()
      }
    }, delay)
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      clearTimeout(timer)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [status, retry])

  const login = useCallback(
    async (email: string, password: string) => {
      await flushPendingLogout()
      const hadPending = hasLogoutPending()
      clearLogoutPending()
      let accessToken: string
      try {
        ;({ accessToken } = await loginRequest({ email, password }))
      } catch (error) {
        if (hadPending) {
          markLogoutPending()
        }
        throw error
      }
      setAccessToken(accessToken)
      setSessionExpired(false)
      let profile: UserProfile
      try {
        profile = await getUserProfile()
        setUser(profile)
      } catch (error) {
        setAccessToken(null)
        void logoutRequest().catch(() => undefined)
        throw error
      }
      setRecovering(false)
      markSessionActive(profile.id)
      updateStatus('authenticated')
    },
    [updateStatus],
  )

  const logout = useCallback(() => {
    markLogoutPending()
    endSession()
    void flushPendingLogout()
  }, [endSession])

  const register = useCallback(
    async (request: RegisterRequest) => {
      await registerRequest(request)
      try {
        await login(request.email, request.password)
      } catch {
        throw new LoginAfterRegisterError()
      }
    },
    [login],
  )

  const updateSettings = useCallback(async (settings: UserSettings) => {
    await updateUserSettings(settings)
    setUser((current) => (current ? { ...current, ...settings } : current))
  }, [])

  const value = useMemo<AuthApi>(
    () => ({ status, user, sessionExpired, login, register, logout, updateSettings }),
    [status, user, sessionExpired, login, register, logout, updateSettings],
  )

  return (
    <AuthContext.Provider value={value}>
      {status === 'unreachable' || (status === 'loading' && recovering) ? (
        <ServerUnreachable onRetry={retry} retrying={status === 'loading'} />
      ) : (
        children
      )}
    </AuthContext.Provider>
  )
}
