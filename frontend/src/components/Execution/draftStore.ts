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
    return parsed && typeof parsed === 'object' && parsed.drafts ? parsed : null
  } catch {
    return null
  }
}

export function saveDrafts(sessionId: string, unit: WeightUnit, drafts: Record<string, SetDraft[]>): void {
  try {
    localStorage.setItem(PREFIX + sessionId, JSON.stringify({ unit, drafts }))
  } catch {
    return
  }
}

export function forgetDrafts(sessionId: string): void {
  try {
    localStorage.removeItem(PREFIX + sessionId)
  } catch {
    return
  }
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
    if (!Array.isArray(kept)) {
      result[exerciseId] = rows
      continue
    }
    const logged = rows.filter((row) => row.done).length
    const length = Math.max(rows.length, kept.length)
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
