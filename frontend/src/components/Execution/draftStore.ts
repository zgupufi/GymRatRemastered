import type { WeightUnit } from '../../api/auth'
import { emptyDraft, type SetDraft } from './sets'

const PREFIX = 'gymrat_drafts:'

interface StoredDrafts {
  unit: WeightUnit
  drafts: Record<string, SetDraft[]>
}

function readStored(sessionId: string): StoredDrafts | null {
  try {
    const parsed = JSON.parse(localStorage.getItem(PREFIX + sessionId) ?? 'null') as StoredDrafts | null
    return parsed && typeof parsed === 'object' && typeof parsed.drafts === 'object' && parsed.drafts ? parsed : null
  } catch {
    return null
  }
}

let lastWritten = ''

export function forgetOtherDrafts(keepSessionId: string | null): void {
  try {
    const stale: string[] = []
    for (let position = 0; position < localStorage.length; position += 1) {
      const key = localStorage.key(position)
      if (key !== null && key.startsWith(PREFIX) && key !== PREFIX + keepSessionId) {
        stale.push(key)
      }
    }
    stale.forEach((key) => localStorage.removeItem(key))
  } catch {
    return
  }
}

export function saveDrafts(sessionId: string, unit: WeightUnit, drafts: Record<string, SetDraft[]>): void {
  const open: Record<string, SetDraft[]> = {}
  for (const [exerciseId, rows] of Object.entries(drafts)) {
    open[exerciseId] = rows.map((row) => (row.done ? { ...emptyDraft(), done: true } : row))
  }
  const text = JSON.stringify({ unit, drafts: open })
  const key = PREFIX + sessionId
  if (text === lastWritten && localStorage.getItem(key) === text) {
    return
  }
  try {
    forgetOtherDrafts(sessionId)
    localStorage.setItem(key, text)
    lastWritten = text
  } catch {
    return
  }
}

function isRow(value: unknown): value is SetDraft {
  if (typeof value !== 'object' || value === null) {
    return false
  }
  const row = value as Record<string, unknown>
  return (
    typeof row.weight === 'string' &&
    typeof row.reps === 'string' &&
    typeof row.done === 'boolean' &&
    (row.effort === null || typeof row.effort === 'number')
  )
}

export function forgetDrafts(sessionId: string): void {
  try {
    localStorage.removeItem(PREFIX + sessionId)
  } catch {
    return
  }
}

function isBlank(row: SetDraft): boolean {
  return row.weight === '' && row.reps === '' && row.effort === null
}

export function restoreDrafts(
  sessionId: string,
  unit: WeightUnit,
  base: Record<string, SetDraft[]>,
): Record<string, SetDraft[]> {
  const stored = readStored(sessionId)
  if (!stored) {
    return base
  }
  const result: Record<string, SetDraft[]> = {}
  for (const [exerciseId, rows] of Object.entries(base)) {
    const kept = stored.drafts[exerciseId]
    if (!Array.isArray(kept) || !kept.every(isRow)) {
      result[exerciseId] = rows
      continue
    }
    const logged = rows.filter((row) => row.done).length
    let length = Math.max(logged, kept.length)
    while (length > Math.max(logged, rows.length) && isBlank(kept[length - 1])) {
      length -= 1
    }
    result[exerciseId] = Array.from({ length }, (_, position) => {
      if (position < logged) {
        return rows[position]
      }
      const typed = kept[position]
      if (!typed || typed.done) {
        return rows[position] ?? emptyDraft()
      }
      const fallback = rows[position] ?? emptyDraft()
      return {
        ...fallback,
        weight: stored.unit === unit ? String(typed.weight ?? '') : fallback.weight,
        reps: String(typed.reps ?? ''),
        effort: typed.effort ?? null,
        ...(typed.adviceAnswered ? { adviceAnswered: true } : {}),
      }
    })
  }
  return result
}
