const STORAGE_KEY = 'gymrat.preload-reload-at'
const HISTORY_KEY = 'preloadReloadAt'
const MIN_INTERVAL_MS = 60_000

let reloading = false

interface Dependencies {
  reload: () => void
  isOnline: () => boolean
  canReach: () => Promise<boolean>
  now: () => number
}

const defaults: Dependencies = {
  reload: () => window.location.reload(),
  isOnline: () => navigator.onLine !== false,
  canReach: async () => {
    try {
      const response = await fetch(window.location.href, { method: 'HEAD', cache: 'no-store' })
      return response.ok
    } catch {
      return false
    }
  },
  now: () => Date.now(),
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

function markReload(time: number): void {
  try {
    sessionStorage.setItem(STORAGE_KEY, String(time))
  } catch {
    void 0
  }
  try {
    const state = window.history.state as Record<string, unknown> | null
    window.history.replaceState({ ...state, [HISTORY_KEY]: time }, '')
  } catch {
    void 0
  }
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
  if (!(await deps.canReach())) {
    reloading = false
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
