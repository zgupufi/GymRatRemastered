import { apiClient } from './client'
import type { Schema } from './schema'

export type SessionHistory = Schema<'SessionHistoryDto'>
export type SessionSummary = Schema<'SessionSummaryDto'>
export type SessionDetail = Schema<'SessionDetailDto'>
export type SetValues = Schema<'SessionSetRequest'>

export function getSessionHistory(
  from: string,
  to: string,
  page: number,
  signal: AbortSignal,
): Promise<SessionHistory> {
  const query = new URLSearchParams({
    from,
    to,
    timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone,
    'pagination.page': String(page),
    'pagination.pageSize': '5',
  })
  return apiClient.get<SessionHistory>(`/api/sessions?${query}`, signal)
}

export function getSessionDetail(id: string, signal: AbortSignal): Promise<SessionDetail> {
  return apiClient.get<SessionDetail>(`/api/sessions/${id}`, signal)
}

export function saveCorrectedSets(
  sessionId: string,
  exerciseId: string,
  sets: SetValues[],
  previousSets: SetValues[],
): Promise<void> {
  return apiClient.put(`/api/sessions/${sessionId}/exercises/${exerciseId}/corrected-sets`, {
    sets,
    previousSets,
  } satisfies Schema<'CorrectedSetsRequest'>)
}

export function deleteSession(id: string): Promise<void> {
  return apiClient.delete(`/api/sessions/${id}`)
}
