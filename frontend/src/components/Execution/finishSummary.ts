import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, LastSession } from '../../api/sessions'
import { displayWeight, unitLabel } from '../../lib/weight'
import { formatWeight } from './formatWeight'
import { bestSetOf, leastHelpSetOf, toEntries, type SetDraft } from './sets'

export interface SetResult {
  weightKg: number
  reps: number
}

export interface ExerciseResult {
  id: string
  name: string
  bodyweight: boolean
  assisted: boolean
  best: SetResult | null
  lastBest: SetResult | null
  planned: boolean
}

export interface WorkoutResult {
  sets: number
  volumeKg: number
  totalReps: number
  lastVolumeKg: number | null
  exercises: ExerciseResult[]
}

export interface SummaryComparison {
  last: LastSession
  targets: ExerciseTarget[]
}

const LIGHTER_REASONS = ['Deload', 'ReducedVolume', 'ReducedLoadAndVolume']

function isPlannedLower(target: ExerciseTarget | undefined): boolean {
  return Boolean(target && (target.deload || LIGHTER_REASONS.includes(target.reason)))
}

function lastVolume(last: LastSession | undefined, assistedIds: Set<string>): number {
  return (last?.exercises ?? [])
    .filter((exercise) => !assistedIds.has(exercise.exerciseId))
    .reduce((sum, exercise) => sum + exercise.sets.reduce((inner, set) => inner + set.weightKg * set.reps, 0), 0)
}

export function summarize(
  exercises: { id: string; name: string; equipment?: string | null; isAssisted?: boolean }[],
  drafts: Record<string, SetDraft[]>,
  unit: WeightUnit,
  comparison?: SummaryComparison,
): WorkoutResult {
  let sets = 0
  let volumeKg = 0
  let totalReps = 0
  const results = exercises.map((exercise) => {
    const entries = toEntries(drafts[exercise.id] ?? [], unit)
    for (const entry of entries) {
      sets += 1
      if (!exercise.isAssisted) {
        volumeKg += entry.weightKg * entry.reps
      }
      totalReps += entry.reps
    }
    const lastSets = comparison?.last.exercises.find((item) => item.exerciseId === exercise.id)?.sets ?? []
    const pick = exercise.isAssisted ? leastHelpSetOf : bestSetOf
    const lastBest = pick(lastSets)
    return {
      id: exercise.id,
      name: exercise.name,
      bodyweight: exercise.equipment === 'Bodyweight',
      assisted: exercise.isAssisted === true,
      best: pick(entries),
      lastBest: lastBest ? { weightKg: lastBest.weightKg, reps: lastBest.reps } : null,
      planned: isPlannedLower(comparison?.targets.find((target) => target.exerciseId === exercise.id)),
    }
  })
  const done = results.filter((result) => result.best !== null)
  const lastIds = new Set(
    (comparison?.last.exercises ?? []).filter((item) => item.sets.length > 0).map((item) => item.exerciseId),
  )
  const sameExercises = done.length > 0 && done.length === lastIds.size && done.every((item) => lastIds.has(item.id))
  const assistedIds = new Set(exercises.filter((exercise) => exercise.isAssisted).map((exercise) => exercise.id))
  const comparable = comparison !== undefined && sameExercises && !done.some((item) => item.planned)
  return {
    sets,
    volumeKg,
    totalReps,
    lastVolumeKg: comparable ? lastVolume(comparison.last, assistedIds) : null,
    exercises: done,
  }
}

export function formatSet(set: SetResult, unit: WeightUnit, bodyweight: boolean): string {
  return `${formatWeight(set.weightKg, unit, bodyweight)} × ${set.reps}`
}

export function compareText(item: ExerciseResult, unit: WeightUnit): string | null {
  if (!item.best || !item.lastBest) {
    return null
  }
  const { best, lastBest } = item
  const last = `Last time ${formatSet(lastBest, unit, item.bodyweight)}`
  if (item.planned) {
    return last
  }
  const added = displayWeight(best.weightKg, unit) - displayWeight(lastBest.weightKg, unit)
  const more = best.reps - lastBest.reps
  if (item.assisted) {
    return assistedCompareText(added, more, last, unit)
  }
  if (added === 0 && more === 0) {
    return 'Same as last time'
  }
  if (added > 0) {
    const gain = `+${added} ${unitLabel(unit).toLowerCase()}`
    return more < 0 ? `${gain}, ${repCount(-more)} fewer since last time` : `${gain} since last time`
  }
  if (added === 0 && more > 0) {
    return `+${repCount(more)} since last time`
  }
  return last
}

function assistedCompareText(added: number, more: number, last: string, unit: WeightUnit): string {
  if (added === 0 && more === 0) {
    return 'Same as last time'
  }
  if (added < 0) {
    const gain = `${-added} ${unitLabel(unit).toLowerCase()} less help`
    return more < 0 ? `${gain}, ${repCount(-more)} fewer since last time` : `${gain} since last time`
  }
  return added === 0 && more > 0 ? `+${repCount(more)} since last time` : last
}

function repCount(count: number): string {
  return `${count} ${count === 1 ? 'rep' : 'reps'}`
}

export function volumeCompareText(result: WorkoutResult, unit: WeightUnit): string | null {
  if (result.lastVolumeKg === null || result.volumeKg === 0) {
    return null
  }
  const unitName = unitLabel(unit).toLowerCase()
  const difference = displayWeight(result.volumeKg - result.lastVolumeKg, unit)
  if (difference > 0) {
    return `Volume +${difference.toLocaleString('en-US')} ${unitName} since last time`
  }
  if (difference === 0) {
    return 'Volume same as last time'
  }
  return `Volume last time ${displayWeight(result.lastVolumeKg, unit).toLocaleString('en-US')} ${unitName}`
}
