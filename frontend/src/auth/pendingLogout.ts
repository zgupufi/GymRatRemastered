import { logout as logoutRequest } from '../api/auth'
import { ApiError } from '../api/client'
import { clearLogoutPending, hasLogoutPending } from './sessionHint'

let flushing: Promise<void> | null = null

function isLost(error: unknown): boolean {
  return error instanceof ApiError && (error.status === 0 || error.status >= 500)
}

export function flushPendingLogout(): Promise<void> {
  if (!hasLogoutPending()) {
    return Promise.resolve()
  }
  flushing ??= logoutRequest()
    .then(clearLogoutPending, (error: unknown) => {
      if (!isLost(error)) {
        clearLogoutPending()
      }
    })
    .finally(() => {
      flushing = null
    })
  return flushing
}
