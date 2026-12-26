import { apiClient } from './client'
import type { Schema } from './schema'

export type UserProfile = Schema<'UserProfileDto'>

export type TrainingLevel = NonNullable<Schema<'TrainingLevel'>>

type SettingsRequest = Schema<'UpdateUserSettingsRequest'>

export type UserSettings = {
  weightUnit: NonNullable<SettingsRequest['weightUnit']>
  defaultRestTimeSeconds: NonNullable<SettingsRequest['defaultRestTimeSeconds']>
  trainingLevel: SettingsRequest['trainingLevel']
}

export function getUserProfile(signal?: AbortSignal): Promise<UserProfile> {
  return apiClient.get<UserProfile>('/api/users/me', signal)
}

export function updateUserSettings(settings: UserSettings): Promise<void> {
  return apiClient.patch('/api/users/me/settings', settings)
}

export function changePassword(currentPassword: string, newPassword: string): Promise<void> {
  return apiClient.post('/api/users/me/password', {
    currentPassword,
    newPassword,
  } satisfies Schema<'ChangePasswordRequest'>)
}

export function deleteAccount(password: string): Promise<void> {
  return apiClient.delete('/api/users/me', { password } satisfies Schema<'DeleteAccountRequest'>)
}

export function downloadExport(signal?: AbortSignal): Promise<Blob> {
  return apiClient.download('/api/users/me/export', signal)
}

function localTimeZone(): string | undefined {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || undefined
  } catch {
    return undefined
  }
}

export function downloadSetsCsv(signal?: AbortSignal): Promise<Blob> {
  const timeZone = localTimeZone()
  const query = timeZone ? `?timeZone=${encodeURIComponent(timeZone)}` : ''
  return apiClient.download(`/api/users/me/export/sets${query}`, signal)
}
