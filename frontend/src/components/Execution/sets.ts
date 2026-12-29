import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, SessionSet, SessionSetEntry } from '../../api/sessions'
import { displayWeight, restoredWeight, toKilograms } from '../../lib/weight'
import { hasFewerSets } from './targetExplanation'

export interface SetDraft {
  weight: string
  reps: string
  done: boolean
  effort: number | null
  adviceAnswered?: boolean
}

const DEFAULT_SETS = 3
export const MAX_WEIGHT_KG = 2000
export const MAX_REPS = 1000
export const MAX_SETS = 50

export const EFFORT_OPTIONS = [
  { value: 3, label: 'Easy' },
  { value: 2, label: 'Good' },
  { value: 1, label: 'Hard' },
  { value: 0, label: 'Max' },
] as const

export function effortLabel(repsInReserve: number | null | undefined): string | null {
  return EFFORT_OPTIONS.find((option) => option.value === repsInReserve)?.label ?? null
}

export function emptyDraft(): SetDraft {
  return { weight: '', reps: '', done: false, effort: null }
}

export function emptyDrafts(targetSets: number): SetDraft[] {
  const count = targetSets > 0 ? targetSets : DEFAULT_SETS
  return Array.from({ length: count }, emptyDraft)
}

export function suggestedSets(targetSets: number, target: ExerciseTarget | undefined): number {
  return target && hasFewerSets(target) ? target.sets : targetSets
}

export function changesPrescription(previous: ExerciseTarget | undefined, next: ExerciseTarget | undefined): boolean {
  return (
    previous?.reason !== next?.reason ||
    previous?.sets !== next?.sets ||
    previous?.weightKg !== next?.weightKg ||
    previous?.reps !== next?.reps
  )
}

export function isUntouched(drafts: SetDraft[]): boolean {
  return drafts.every((draft) => !draft.done && isPristine(draft))
}

export function restoreSets(drafts: SetDraft[], count: number): SetDraft[] {
  let restored = drafts
  while (restored.length < Math.min(count, MAX_SETS)) {
    restored = addDraft(restored)
  }
  return restored
}

function loggedDrafts(saved: SessionSet[], unit: WeightUnit): SetDraft[] {
  return [...saved]
    .sort((a, b) => a.setNumber - b.setNumber)
    .map((set) => ({
      weight: String(restoredWeight(set.weightKg, unit)),
      reps: String(set.reps),
      done: true,
      effort: set.repsInReserve ?? null,
    }))
}

export function draftsFromSaved(targetSets: number, saved: SessionSet[] | undefined, unit: WeightUnit): SetDraft[] {
  const drafts = emptyDrafts(targetSets)
  const logged = loggedDrafts(saved ?? [], unit)
  while (drafts.length < logged.length) {
    drafts.push(emptyDraft())
  }
  logged.forEach((draft, position) => {
    drafts[position] = draft
  })
  return drafts
}

function isPristine(draft: SetDraft): boolean {
  return draft.weight === '' && draft.reps === '' && draft.effort === null
}

function sameNumber(left: string, right: string): boolean {
  const a = Number(left.replace(',', '.'))
  const b = Number(right.replace(',', '.'))
  return left === right || (left !== '' && right !== '' && Number.isFinite(a) && a === b)
}

function sameLogged(left: SetDraft[], right: SetDraft[]): boolean {
  return (
    left.length === right.length &&
    left.every(
      (draft, position) =>
        sameNumber(draft.weight, right[position].weight) &&
        draft.reps === right[position].reps &&
        draft.effort === right[position].effort,
    )
  )
}

export function mergeServerSets(drafts: SetDraft[], saved: SessionSet[], unit: WeightUnit): SetDraft[] {
  const logged = loggedDrafts(saved, unit)
  const local = drafts.filter((draft) => draft.done)
  if (sameLogged(local, logged)) {
    return drafts
  }
  const merged = [...logged, ...drafts.filter((draft) => !draft.done)]
  while (merged.length > Math.max(drafts.length, logged.length + 1) && isPristine(merged[merged.length - 1])) {
    merged.pop()
  }
  while (merged.length < drafts.length || merged.length === logged.length) {
    merged.push(emptyDraft())
  }
  return merged
}

export function addDraft(drafts: SetDraft[]): SetDraft[] {
  if (drafts.length >= MAX_SETS) {
    return drafts
  }
  const last = drafts[drafts.length - 1]
  return [...drafts, { ...emptyDraft(), weight: last?.weight ?? '', reps: last?.reps ?? '' }]
}

export function canRemoveLast(drafts: SetDraft[]): boolean {
  return drafts.length > 1 && !drafts[drafts.length - 1].done
}

export function removeLastDraft(drafts: SetDraft[]): SetDraft[] {
  return canRemoveLast(drafts) ? drafts.slice(0, -1) : drafts
}

export function applyTarget(drafts: SetDraft[], target: ExerciseTarget, unit: WeightUnit): SetDraft[] {
  const weight = target.weightKg === null ? null : String(displayWeight(target.weightKg, unit))
  return drafts.map((draft) =>
    draft.done ? draft : { ...draft, weight: weight ?? draft.weight, reps: String(target.reps) },
  )
}

export function answerAdvice(drafts: SetDraft[], sourceIndex: number, weight: string): SetDraft[] {
  return drafts.map((draft, index) => {
    if (index === sourceIndex) {
      return { ...draft, adviceAnswered: true }
    }
    return draft.done ? draft : { ...draft, weight }
  })
}

export function parseWeight(value: string): number {
  return Number(value.replace(',', '.'))
}

export function isValidDraft(draft: SetDraft, unit: WeightUnit): boolean {
  if (draft.weight === '' || draft.reps === '') {
    return false
  }
  const weight = parseWeight(draft.weight)
  const reps = Number(draft.reps)
  return (
    Number.isFinite(weight) &&
    Number.isInteger(reps) &&
    weight >= 0 &&
    toKilograms(weight, unit) <= MAX_WEIGHT_KG &&
    reps >= 1 &&
    reps <= MAX_REPS
  )
}

export function toEntries(drafts: SetDraft[], unit: WeightUnit): SessionSetEntry[] {
  return drafts
    .filter((draft) => draft.done && isValidDraft(draft, unit))
    .map((draft) => ({
      reps: Number(draft.reps),
      weightKg: toKilograms(parseWeight(draft.weight), unit),
      ...(draft.effort === null ? {} : { repsInReserve: draft.effort }),
    }))
}

export function previousFor(previous: SessionSet[] | undefined, setNumber: number): SessionSet | undefined {
  return previous?.find((set) => set.setNumber === setNumber)
}

export interface ExerciseResult {
  name: string
  best: { weightKg: number; reps: number } | null
}

export interface WorkoutResult {
  sets: number
  volumeKg: number
  exercises: ExerciseResult[]
}

const MAX_ESTIMATE_REPS = 12
const MAX_ESTIMATE_REPS_IN_RESERVE = 3

interface ComparableSet {
  weightKg: number
  reps: number
  repsInReserve?: number | null
}

export function estimatedOneRepMax(set: ComparableSet): number {
  const repsToFailure = set.reps + (set.repsInReserve ?? 0)
  return repsToFailure === 1 ? set.weightKg : set.weightKg * (1 + repsToFailure / 30)
}

function hasUsableEffort(set: ComparableSet): boolean {
  return set.repsInReserve != null && set.repsInReserve >= 0 && set.repsInReserve <= MAX_ESTIMATE_REPS_IN_RESERVE
}

export function bestSetOf<T extends ComparableSet>(sets: T[]): T | null {
  const estimable = sets.filter((set) => set.weightKg > 0 && set.reps <= MAX_ESTIMATE_REPS)
  const informative = estimable.filter(hasUsableEffort)
  const pool = informative.length > 0 ? informative : estimable
  const compare = pool.length > 0 ? compareEstimates : compareLoads
  return pickBest(pool.length > 0 ? pool : sets, compare)
}

function pickBest<T>(sets: T[], compare: (a: T, b: T) => number): T | null {
  let best: T | null = null
  for (const set of sets) {
    if (best === null || compare(set, best) > 0) {
      best = set
    }
  }
  return best
}

function compareEstimates(a: ComparableSet, b: ComparableSet): number {
  return estimatedOneRepMax(a) - estimatedOneRepMax(b) || a.weightKg - b.weightKg || a.reps - b.reps
}

function compareLoads(a: ComparableSet, b: ComparableSet): number {
  return a.weightKg - b.weightKg || a.reps - b.reps
}

export function leastHelpSetOf<T extends ComparableSet>(sets: T[]): T | null {
  return pickBest(sets, (a, b) => b.weightKg - a.weightKg || a.reps - b.reps)
}

export function summarize(
  exercises: { id: string; name: string; isAssisted?: boolean }[],
  drafts: Record<string, SetDraft[]>,
  unit: WeightUnit,
): WorkoutResult {
  let sets = 0
  let volumeKg = 0
  const results = exercises.map((exercise) => {
    const entries = toEntries(drafts[exercise.id] ?? [], unit)
    for (const entry of entries) {
      sets += 1
      if (!exercise.isAssisted) {
        volumeKg += entry.weightKg * entry.reps
      }
    }
    return { name: exercise.name, best: exercise.isAssisted ? leastHelpSetOf(entries) : bestSetOf(entries) }
  })
  return { sets, volumeKg, exercises: results.filter((result) => result.best !== null) }
}

const ASSISTED_EXERCISE_IDS = new Set(['01a17eb2-f807-7e3c-a4ac-1c1dacfa3216', '01a17eb2-f837-750f-a94b-6ecfb2d41104'])

export function isAssistedExercise(exerciseId: string, flagged?: boolean | null): boolean {
  return flagged === true || ASSISTED_EXERCISE_IDS.has(exerciseId)
}
