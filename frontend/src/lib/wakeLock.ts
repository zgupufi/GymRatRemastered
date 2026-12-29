import { useEffect } from 'react'

export function useScreenWakeLock(): void {
  useEffect(() => {
    if (typeof navigator === 'undefined' || !('wakeLock' in navigator)) {
      return
    }
    let sentinel: WakeLockSentinel | null = null
    let pending = false
    let cancelled = false

    const release = (lock: WakeLockSentinel) => {
      void lock.release().catch(() => undefined)
    }

    const acquire = async () => {
      if (cancelled || pending || sentinel || document.visibilityState !== 'visible') {
        return
      }
      pending = true
      try {
        const lock = await navigator.wakeLock.request('screen')
        if (cancelled) {
          release(lock)
          return
        }
        sentinel = lock
        lock.addEventListener('release', () => {
          if (sentinel === lock) {
            sentinel = null
          }
        })
      } catch {
        sentinel = null
      } finally {
        pending = false
      }
    }

    const onVisible = () => {
      if (document.visibilityState === 'visible') {
        void acquire()
      }
    }
    const onClick = () => {
      void acquire()
    }

    void acquire()
    document.addEventListener('visibilitychange', onVisible)
    document.addEventListener('click', onClick)
    return () => {
      cancelled = true
      document.removeEventListener('visibilitychange', onVisible)
      document.removeEventListener('click', onClick)
      if (sentinel) {
        release(sentinel)
        sentinel = null
      }
    }
  }, [])
}
