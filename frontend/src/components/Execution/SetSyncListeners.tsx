import { useEffect } from 'react'
import { retryRefused } from './setOutbox'
import { useToast } from '../ui/ToastContext'
import { flushSets, onLateSets } from './setSync'
import { useSetSyncIdentity } from './useSetSyncIdentity'

export function SetSync() {
  useSetSyncIdentity()
  const { showToast } = useToast()
  useEffect(
    () =>
      onLateSets((workoutName, count) =>
        showToast(
          'success',
          `${count} ${count === 1 ? 'set' : 'sets'} from this phone ${count === 1 ? 'was' : 'were'} added to your finished ${workoutName} workout.`,
        ),
      ),
    [showToast],
  )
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
