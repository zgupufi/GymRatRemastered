import type { Schema } from './schema'

const BASE_URL: string = import.meta.env.VITE_API_BASE_URL ?? ''

export interface FieldError {
  property: string
  message: string
}

export interface ApiErrorBody {
  code: string
  message: string
  errors?: FieldError[]
  exerciseId?: string
}

export class ApiError extends Error {
  readonly status: number
  readonly code?: string
  readonly fieldErrors: FieldError[]
  readonly exerciseId?: string

  constructor(status: number, message: string, code?: string, fieldErrors: FieldError[] = [], exerciseId?: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.fieldErrors = fieldErrors
    this.exerciseId = exerciseId
  }
}

function isApiErrorBody(value: unknown): value is ApiErrorBody {
  return (
    typeof value === 'object' &&
    value !== null &&
    typeof (value as ApiErrorBody).code === 'string' &&
    typeof (value as ApiErrorBody).message === 'string'
  )
}

const INVALID_REFRESH_TOKEN_CODE = 'BLException_AuthService_InvalidRefreshToken'

export type RefreshOutcome = 'refreshed' | 'rejected' | 'unavailable' | 'userChanged'

let accessToken: string | null = null
let tokenUserId: string | null = null
let userChangedHandler: (() => void) | null = null
let unauthorizedHandler: (() => void) | null = null
let refreshInFlight: Promise<RefreshOutcome> | null = null

export function setUnauthorizedHandler(handler: (() => void) | null): void {
  unauthorizedHandler = handler
}

export function setUserChangedHandler(handler: (() => void) | null): void {
  userChangedHandler = handler
}

function readSubject(token: string | null): string | null {
  const payload = token?.split('.')[1]
  if (!payload) {
    return null
  }
  try {
    const base64 = payload.replace(/-/g, '+').replace(/_/g, '/')
    const claims: unknown = JSON.parse(atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '=')))
    const subject = (claims as { sub?: unknown } | null)?.sub
    return typeof subject === 'string' ? subject : null
  } catch {
    return null
  }
}

export function setAccessToken(token: string | null): void {
  accessToken = token
  tokenUserId = readSubject(token)
}

const REFRESH_TIMEOUT_MS = 10_000
const REFRESH_LOCK_NAME = 'gymrat-refresh'
const REFRESH_LOCK_WAIT_MS = 5_000

async function requestRefresh(): Promise<RefreshOutcome> {
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), REFRESH_TIMEOUT_MS)
  try {
    return await readRefresh(controller.signal)
  } catch {
    return 'unavailable'
  } finally {
    clearTimeout(timer)
  }
}

async function readRefresh(signal: AbortSignal): Promise<RefreshOutcome> {
  const response = await fetch(`${BASE_URL}/api/auth/refresh`, {
    method: 'POST',
    credentials: 'include',
    headers: { Accept: 'application/json', 'Accept-Language': 'en' },
    signal,
  })

  const body: unknown = await response.json().catch(() => null)
  if (!response.ok) {
    const rejected = response.status === 401 || (isApiErrorBody(body) && body.code === INVALID_REFRESH_TOKEN_CODE)
    return rejected ? 'rejected' : 'unavailable'
  }
  if (typeof body === 'object' && body !== null && typeof (body as Schema<'LoginResponse'>).accessToken === 'string') {
    const nextToken = (body as Schema<'LoginResponse'>).accessToken
    const nextUserId = readSubject(nextToken)
    if (tokenUserId && nextUserId && tokenUserId !== nextUserId) {
      return 'userChanged'
    }
    accessToken = nextToken
    tokenUserId = nextUserId
    return 'refreshed'
  }
  return 'unavailable'
}

async function requestRefreshInTurn(): Promise<RefreshOutcome> {
  const locks = typeof navigator === 'undefined' ? undefined : (navigator as { locks?: LockManager }).locks
  if (!locks) {
    return requestRefresh()
  }
  const waiting = new AbortController()
  const timer = setTimeout(() => waiting.abort(), REFRESH_LOCK_WAIT_MS)
  let acquired = false
  try {
    return await locks.request(REFRESH_LOCK_NAME, { signal: waiting.signal }, () => {
      acquired = true
      clearTimeout(timer)
      return requestRefresh()
    })
  } catch {
    return acquired ? 'unavailable' : requestRefresh()
  } finally {
    clearTimeout(timer)
  }
}

export function refreshSession(): Promise<RefreshOutcome> {
  refreshInFlight ??= requestRefreshInTurn().finally(() => {
    refreshInFlight = null
  })
  return refreshInFlight
}

type ApiRequestInit = Omit<RequestInit, 'headers'> & { headers?: Record<string, string> }

function unlessAborted<T>(pending: Promise<T>, signal: AbortSignal | null | undefined): Promise<T> {
  if (!signal) {
    return pending
  }
  return new Promise((resolve, reject) => {
    const abort = () => reject(new ApiError(0, 'Network request failed'))
    if (signal.aborted) {
      abort()
      return
    }
    signal.addEventListener('abort', abort, { once: true })
    void pending.then(resolve, reject).finally(() => signal.removeEventListener('abort', abort))
  })
}

async function send(path: string, init?: ApiRequestInit, retried = false): Promise<Response> {
  let response: Response
  try {
    response = await fetch(`${BASE_URL}${path}`, {
      credentials: 'include',
      ...init,
      headers: {
        Accept: 'application/json',
        'Accept-Language': 'en',
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
        ...init?.headers,
      },
    })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw error
    }
    throw new ApiError(0, 'Network request failed')
  }

  if (!response.ok) {
    if (response.status === 401 && accessToken) {
      const outcome = retried ? 'rejected' : await unlessAborted(refreshSession(), init?.signal)
      if (outcome === 'refreshed') {
        return send(path, init, true)
      }
      if (outcome === 'rejected') {
        unauthorizedHandler?.()
      }
      if (outcome === 'userChanged') {
        userChangedHandler?.()
        throw new ApiError(0, 'Network request failed')
      }
      if (outcome === 'unavailable') {
        throw new ApiError(0, 'Network request failed')
      }
    }
    const body: unknown = await response.json().catch(() => null)
    if (isApiErrorBody(body)) {
      throw new ApiError(response.status, body.message, body.code, body.errors ?? [], body.exerciseId)
    }
    throw new ApiError(response.status, `Request failed with status ${response.status}`)
  }

  return response
}

async function request<T>(path: string, init?: ApiRequestInit): Promise<T> {
  const response = await send(path, init)
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

function withJsonBody(method: string, body: unknown): ApiRequestInit {
  return {
    method,
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  }
}

export const apiClient = {
  get: <T>(path: string, signal?: AbortSignal) => request<T>(path, { signal }),
  post: <T = void>(path: string, body: unknown, signal?: AbortSignal) =>
    request<T>(path, { ...withJsonBody('POST', body), signal }),
  put: (path: string, body: unknown, signal?: AbortSignal) =>
    request<void>(path, { ...withJsonBody('PUT', body), signal }),
  patch: <T = void>(path: string, body: unknown) => request<T>(path, withJsonBody('PATCH', body)),
  delete: (path: string, body?: unknown) =>
    request<void>(path, body === undefined ? { method: 'DELETE' } : withJsonBody('DELETE', body)),
  download: async (path: string, signal?: AbortSignal) => (await send(path, { signal })).blob(),
}
