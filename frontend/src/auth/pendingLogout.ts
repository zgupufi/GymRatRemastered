import { logout as logoutRequest } from '../api/auth'
import { ApiError } from '../api/client'
import { clearLogoutPending, hasLogoutPending } from './sessionHint'

const LOGOUT_TIMEOUT_MS = 10_000
const NOT_DELIVERED_STATUSES = new Set([0, 408, 429])

let flushing: Promise<void> | null = null

function notDelivered(error: unknown): boolean {
  return !(error instanceof ApiError) || NOT_DELIVERED_STATUSES.has(error.status) || error.status >= 500
}

async function sendLogout(): Promise<void> {
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), LOGOUT_TIMEOUT_MS)
  try {
    await logoutRequest(controller.signal)
    clearLogoutPending()
  } catch (error) {
    if (!notDelivered(error)) {
      clearLogoutPending()
    }
  } finally {
    clearTimeout(timer)
  }
}

export function flushPendingLogout(): Promise<void> {
  if (!hasLogoutPending()) {
    return Promise.resolve()
  }
  flushing ??= sendLogout().finally(() => {
    flushing = null
  })
  return flushing
}
