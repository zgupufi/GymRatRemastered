export const SESSION_HINT_KEY = 'gymrat.signedIn'
const HINT_KEY = SESSION_HINT_KEY
const PENDING_LOGOUT_KEY = 'gymrat.logoutPending'
const LEGACY_HINT_VALUE = '1'
const LEGACY_TOKEN_KEY = 'gymrat.session'
const SESSION_COOKIE = 'gymrat_session'

function hasSessionCookie(): boolean {
  try {
    return document.cookie.split(';').some((entry) => entry.trim() === `${SESSION_COOKIE}=1`)
  } catch {
    return false
  }
}

function removeSessionCookie(): void {
  try {
    document.cookie = `${SESSION_COOKIE}=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT`
  } catch {
    return
  }
}

export function hasSessionHint(): boolean {
  try {
    localStorage.removeItem(LEGACY_TOKEN_KEY)
    if (localStorage.getItem(HINT_KEY)) {
      return true
    }
  } catch {
    return hasSessionCookie()
  }

  return hasSessionCookie()
}

export function markSessionActive(userId?: string): void {
  try {
    localStorage.setItem(HINT_KEY, userId ?? LEGACY_HINT_VALUE)
  } catch {
    return
  }
}

export function clearSessionHint(): void {
  removeSessionCookie()

  try {
    localStorage.removeItem(HINT_KEY)
  } catch {
    return
  }
}

export function isLegacyHintValue(value: string | null): boolean {
  return value === LEGACY_HINT_VALUE
}

export function hasLogoutPending(): boolean {
  try {
    return localStorage.getItem(PENDING_LOGOUT_KEY) !== null
  } catch {
    return false
  }
}

export function markLogoutPending(): void {
  try {
    localStorage.setItem(PENDING_LOGOUT_KEY, '1')
  } catch {
    return
  }
}

export function clearLogoutPending(): void {
  try {
    localStorage.removeItem(PENDING_LOGOUT_KEY)
  } catch {
    return
  }
}
