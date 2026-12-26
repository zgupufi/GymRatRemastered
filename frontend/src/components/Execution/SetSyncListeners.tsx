import { useEffect } from 'react'
import { retryRefused } from './setOutbox'
import { flushSets } from './setSync'
import { useSetSyncIdentity } from './useSetSyncIdentity'

export function SetSync() {
  useSetSyncIdentity()
  useEffect(() => {
    const resume = () => {
      if (document.visibilityState === 'visible') {
        retryRefused()
        void flushSets()
      }
    }
    const reconnect = () => {
      retryRefused()
      void flushSets()
    }
    window.addEventListener('online', reconnect)
    document.addEventListener('visibilitychange', resume)
    return () => {
      window.removeEventListener('online', reconnect)
      document.removeEventListener('visibilitychange', resume)
    }
  }, [])
  return null
}
