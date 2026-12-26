const HINT_KEY = 'gymrat.signedIn'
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
    if (localStorage.getItem(HINT_KEY) === '1') {
      return true
    }
  } catch {
    return hasSessionCookie()
  }

  return hasSessionCookie()
}

export function markSessionActive(): void {
  try {
    localStorage.setItem(HINT_KEY, '1')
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
