import { apiClient } from './client'
import { toQuery, type PagedResult } from './pagination'
import type { Schema } from './schema'

export type Deload = Schema<'DeloadDto'>

const CURRENT_PAGE_SIZE = 100
const WRITE_TIMEOUT_MS = 15_000

export function getDeloads(signal?: AbortSignal): Promise<PagedResult<Deload>> {
  return apiClient.get<PagedResult<Deload>>(`/api/deloads${toQuery({ pageSize: CURRENT_PAGE_SIZE })}`, signal)
}

export function acceptDeload(workoutId: string, exerciseId: string): Promise<Schema<'CreateDeloadResponse'>> {
  return apiClient.post<Schema<'CreateDeloadResponse'>>(
    '/api/deloads',
    { workoutId, exerciseId } satisfies Schema<'DeloadOfferRequest'>,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export function declineDeload(workoutId: string, exerciseId: string): Promise<void> {
  return apiClient.post(
    '/api/deloads/decline',
    { workoutId, exerciseId } satisfies Schema<'DeloadOfferRequest'>,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export function endDeload(id: string): Promise<void> {
  return apiClient.post(`/api/deloads/${id}/end`, {}, AbortSignal.timeout(WRITE_TIMEOUT_MS))
}
