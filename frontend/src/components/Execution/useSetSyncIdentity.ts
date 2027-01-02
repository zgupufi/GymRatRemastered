import { useEffect } from 'react'
import { useAuth } from '../../auth/AuthContext'
import { configureSetSync } from './setSync'

export function useSetSyncIdentity(): void {
  const { status, user } = useAuth()
  const signedIn = status === 'authenticated' && user !== null
  const userId = user?.id ?? null
  useEffect(() => {
    configureSetSync(signedIn, userId)
  }, [signedIn, userId])
}
