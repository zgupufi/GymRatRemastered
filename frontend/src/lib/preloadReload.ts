const STORAGE_KEY = 'gymrat.preload-reload-at'
const HISTORY_KEY = 'preloadReloadAt'
const MIN_INTERVAL_MS = 60_000
const REACH_TIMEOUT_MS = 5000

let reloading = false

interface Dependencies {
  reload: () => void
  isOnline: () => boolean
  canReach: () => Promise<boolean>
  now: () => number
  showFailure: () => void
}

const defaults: Dependencies = {
  reload: () => window.location.reload(),
  isOnline: () => navigator.onLine !== false,
  canReach: async () => {
    try {
      const response = await fetch(window.location.href, {
        method: 'HEAD',
        cache: 'no-store',
        signal: AbortSignal.timeout(REACH_TIMEOUT_MS),
      })
      return response.ok
    } catch {
      return false
    }
  },
  now: () => Date.now(),
  showFailure: () => {
    if (document.querySelector('.preload-failed')) {
      return
    }
    const notice = document.createElement('div')
    notice.className = 'preload-failed'
    notice.setAttribute('role', 'alert')
    notice.textContent = 'Part of the app could not be loaded. Check your connection and reload the page.'
    document.body.appendChild(notice)
  },
}

function readStoredTime(): number | null {
  try {
    const value = sessionStorage.getItem(STORAGE_KEY)
    return value === null ? null : Number(value)
  } catch {
    return null
  }
}

function readHistoryTime(): number | null {
  const value = (window.history.state as Record<string, unknown> | null)?.[HISTORY_KEY]
  return typeof value === 'number' ? value : null
}

function lastReload(): number | null {
  const times = [readStoredTime(), readHistoryTime()].filter(
    (time): time is number => time !== null && Number.isFinite(time),
  )
  return times.length === 0 ? null : Math.max(...times)
}

function markInStorage(time: number): void {
  try {
    sessionStorage.setItem(STORAGE_KEY, String(time))
  } catch {
    return
  }
}

function markInHistory(time: number): void {
  try {
    const state = window.history.state as Record<string, unknown> | null
    window.history.replaceState({ ...state, [HISTORY_KEY]: time }, '')
  } catch {
    return
  }
}

function markReload(time: number): void {
  markInStorage(time)
  markInHistory(time)
}

export async function handlePreloadError(event: Event, overrides: Partial<Dependencies> = {}): Promise<void> {
  const deps = { ...defaults, ...overrides }
  if (reloading) {
    event.preventDefault()
    return
  }
  const now = deps.now()
  const last = lastReload()
  if (last !== null && now - last < MIN_INTERVAL_MS) {
    return
  }
  if (!deps.isOnline()) {
    return
  }
  reloading = true
  event.preventDefault()
  let reachable = false
  try {
    reachable = await deps.canReach()
  } catch {
    reachable = false
  }
  if (!reachable) {
    reloading = false
    deps.showFailure()
    return
  }
  markReload(now)
  deps.reload()
}

export function resetPreloadReloadForTests(): void {
  reloading = false
}

export function installPreloadReload(): void {
  window.addEventListener('vite:preloadError', (event) => void handlePreloadError(event))
}
