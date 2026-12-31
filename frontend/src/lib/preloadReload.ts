const STORAGE_KEY = 'gymrat.preload-reload-at'
const MIN_INTERVAL_MS = 60_000

function readLastReload(): number | null {
  try {
    const value = sessionStorage.getItem(STORAGE_KEY)
    return value === null ? null : Number(value)
  } catch {
    return null
  }
}

function writeLastReload(time: number): void {
  try {
    sessionStorage.setItem(STORAGE_KEY, String(time))
  } catch {
    return
  }
}

export function handlePreloadError(event: Event, reload: () => void = () => window.location.reload()): void {
  const last = readLastReload()
  const now = Date.now()
  if (last !== null && Number.isFinite(last) && now - last < MIN_INTERVAL_MS) {
    return
  }
  event.preventDefault()
  writeLastReload(now)
  reload()
}

export function installPreloadReload(): void {
  window.addEventListener('vite:preloadError', (event) => handlePreloadError(event))
}
