import { useEffect } from 'react'
import { flushSets } from './setSync'
import { useSetSyncIdentity } from './useSetSyncIdentity'

export function SetSync() {
  useSetSyncIdentity()
  useEffect(() => {
    const resume = () => {
      if (document.visibilityState === 'visible') {
        void flushSets()
      }
    }
    const reconnect = () => void flushSets()
    window.addEventListener('online', reconnect)
    document.addEventListener('visibilitychange', resume)
    return () => {
      window.removeEventListener('online', reconnect)
      document.removeEventListener('visibilitychange', resume)
    }
  }, [])
  return null
}
