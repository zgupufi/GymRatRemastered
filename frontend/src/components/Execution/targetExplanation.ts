import type { ExerciseTarget, ProgressionReason } from '../../api/sessions'
import { formatEndTime } from '../../lib/endTime'

type ConfidenceLevel = NonNullable<ExerciseTarget['confidence']>
type ConfidenceReason = NonNullable<ExerciseTarget['confidenceReasons']>[number]
type ReasonDetail = NonNullable<ExerciseTarget['reasonDetails']>[number]
type Modifier = NonNullable<ExerciseTarget['modifiers']>[number]

export interface TargetAdjustment {
  title: string
  lines: string[]
}

export type TargetFooter =
  { kind: 'confidence'; level: ConfidenceLevel; strength: number; lines: string[] } | { kind: 'note'; lines: string[] }

const CONFIDENCE_STRENGTH: Record<ConfidenceLevel, number> = { Low: 1, Medium: 2, High: 3 }

const CONFIDENT_LINE = 'Based on several consistent sessions with effort ratings.'

const CONFIDENCE_LINES: [ConfidenceReason, string][] = [
  ['NoEstimate', 'Not enough usable sets to judge your strength yet.'],
  ['FewSessions', 'Based on only a few sessions.'],
  ['RepsTooHighForEffort', 'Estimates above 12 reps are rough.'],
  ['EffortDataNotUsed', 'Based on weight and reps only.'],
  ['LowerBoundOnly', 'Your rated sets felt easy, so your limit is not known yet.'],
  ['SparseEffortData', 'Many recent sessions have no effort ratings.'],
  ['NoHighQualitySets', 'No recent set of 3–10 reps was rated Good, Hard or Max.'],
  ['InconsistentSessions', 'Your recent sessions differ a lot.'],
  ['LongBreak', 'Your last session was a while ago.'],
  ['LimitedSessions', 'More logged sessions will make this firmer.'],
]

const EFFORT_TIP = 'Rate your sets so targets can use your effort.'
const NEAR_LIMIT_TIP = 'Rate a set Good, Hard or Max when it feels that way.'
const NEAR_LIMIT_REASONS: ConfidenceReason[] = ['LowerBoundOnly', 'NoHighQualitySets']

const HOLD_CAUSES: [ReasonDetail, (target: ExerciseTarget) => string][] = [
  ['RepsBelowRange', (target) => `Not every set reached ${target.repsMin} reps.`],
  ['HarderThanTargetEffort', () => 'Your sets felt harder than your target effort.'],
  ['RepeatedLimitSets', () => 'More than one recent set was at your limit.'],
  ['StepTooLarge', () => 'The next weight is a big jump.'],
]

function holdAction(target: ExerciseTarget): string {
  if (target.reasonDetails?.includes('StepTooLarge')) {
    return 'Keep this weight and these reps for now.'
  }
  if (target.reasonDetails?.includes('LoadReduced')) {
    return 'Use the lighter weight and build back up.'
  }
  return target.weightKg === 0 ? 'Do fewer reps and stop with some left.' : 'Keep this weight until it feels easier.'
}

function repsBelowRangeAction(target: ExerciseTarget): string {
  const hold = target.weightKg === 0 ? 'Repeat these reps' : 'Hold this weight'
  return `${hold} until you get ${target.repsMin} reps in every set.`
}

function addRepWhy(target: ExerciseTarget): string {
  if (target.reasonDetails?.includes('StepTooLarge')) {
    return 'The next weight is a big jump. Add reps first.'
  }
  if (target.weightKg === 0) {
    return 'Aim for one more rep than your typical set.'
  }
  const reachedTop = Boolean(target.lastReps?.length) && target.lastReps.every((reps) => reps >= target.repsMax)
  if (reachedTop) {
    return 'Same weight for now, because some lighter sets were a struggle.'
  }
  return target.reps < target.repsMax
    ? `Same weight. Build up to ${target.repsMax} reps, or go heavier sooner if your sets feel easy.`
    : `Same weight. Build up to ${target.repsMax} reps before adding weight.`
}

function fewerSetsAction(target: ExerciseTarget): string {
  if (target.reasonDetails?.includes('LoadReduced')) {
    return 'Use the lighter weight and do fewer sets.'
  }
  return target.weightKg === 0 ? 'Keep these reps and do fewer sets.' : 'Keep the weight and do fewer sets.'
}

function lighterDayAction(target: ExerciseTarget): string {
  if (!target.reasonDetails?.includes('LoadReduced')) {
    return 'Do fewer sets.'
  }
  return hasFewerSets(target) ? 'Use less weight and fewer sets.' : 'Use less weight.'
}

function deloadAction(target: ExerciseTarget): string {
  const volume = hasFewerSets(target) ? 'do fewer sets and reps' : 'do fewer reps'
  const action = target.reasonDetails?.includes('LoadReduced') ? `use less weight, ${volume}` : volume
  return `${action.charAt(0).toUpperCase()}${action.slice(1)}, and stop with more reps left.`
}

export function isRelief(reason: ProgressionReason): boolean {
  return reason === 'ReducedVolume' || reason === 'ReducedLoadAndVolume' || reason === 'Deload'
}

export function hasFewerSets(target: ExerciseTarget): boolean {
  return isRelief(target.reason) && typeof target.plannedSets === 'number' && target.sets < target.plannedSets
}

export function setCountLabel(count: number): string {
  return count === 1 ? '1 set' : `${count} sets`
}

function reliefPeriod(target: ExerciseTarget): string {
  if (target.reliefEndsAt) {
    return `Until ${formatEndTime(target.reliefEndsAt)}.`
  }
  if (target.reason === 'Deload') {
    return 'For one week from your first session of this exercise.'
  }
  return target.reason === 'ReducedVolume'
    ? 'For one week from this session.'
    : 'For your next session of this exercise only.'
}

export function earlySetLimit(target: ExerciseTarget, earlySetCount: number, setsOnScreen: number): number {
  return hasFewerSets(target) ? Math.max(Math.min(earlySetCount, setsOnScreen - 1), 0) : earlySetCount
}

export function reliefNote(target: ExerciseTarget): string | null {
  if (target.deload?.startsNextSession) {
    return 'Your deload starts with your next session of this exercise.'
  }
  if (!isRelief(target.reason)) {
    return null
  }
  const period = reliefPeriod(target)
  const saved =
    typeof target.plannedSets === 'number' && target.sets < target.plannedSets
      ? `Your saved workout keeps ${setCountLabel(target.plannedSets)}.`
      : null
  return [period, saved].filter(Boolean).join(' ')
}

const WHY: Record<ProgressionReason, (target: ExerciseTarget) => string> = {
  NoHistory: () => 'No logged sets yet. Pick a weight you can do in this range at the target effort.',
  IncreaseWeight: (target) => {
    if (target.reasonDetails?.includes('TopOfRangeReached')) {
      return `All your working sets reached ${target.repsMax} reps, so the weight goes up.`
    }
    return target.reasonDetails?.includes('EasierThanTargetEffort')
      ? 'Your sets felt easier than your target effort, so the weight goes up.'
      : 'The weight goes up.'
  },
  AddRep: addRepWhy,
  Hold: (target) => {
    if (target.reasonDetails?.includes('NewRepRange')) {
      return 'First time in this rep range. The weight comes from your recent sets.'
    }
    const cause = HOLD_CAUSES.find(([detail]) => target.reasonDetails?.includes(detail))
    const shortOfReps = cause?.[0] === 'RepsBelowRange' && !target.reasonDetails?.includes('LoadReduced')
    return [cause?.[1](target), shortOfReps ? repsBelowRangeAction(target) : holdAction(target)]
      .filter(Boolean)
      .join(' ')
  },
  Stalled: (target) =>
    [
      'No clear progress over your recent sessions.',
      target.reasonDetails?.includes('StepTooLarge')
        ? 'The next weight is a big jump. Add reps first.'
        : target.reasonDetails?.length
          ? holdAction(target)
          : null,
      'Open the coach after your workout for a plan.',
    ]
      .filter(Boolean)
      .join(' '),
  ReducedVolume: (target) => `No clear progress over several sessions of hard sets. ${fewerSetsAction(target)}`,
  ReducedLoadAndVolume: (target) =>
    `You reached your limit more than once in each of your last two sessions. ${lighterDayAction(target)}`,
  Deload: (target) => `Recovery week. ${deloadAction(target)}`,
}

function isHeldForReadiness(target: ExerciseTarget): boolean {
  return Boolean(
    target.modifiers?.some((modifier) => modifier === 'ReadinessHeldWeight' || modifier === 'ReadinessHeldReps'),
  )
}

const FLAT_WITHOUT_EFFORT =
  'The same for several sessions. Rate your sets, so the app can tell a plateau from sets that are too easy.'

const BODYWEIGHT_FIRST_TIME =
  'No logged sets yet. Do reps in this range at the target effort. Extra weight is optional.'

const ASSISTED_WHY: Partial<Record<ProgressionReason, string>> = {
  NoHistory: 'No logged sets yet. Pick the help you need to do this range.',
  IncreaseWeight: 'All your sets reached the top of the range, so you get less help.',
  AddRep: 'Same help, aim for one more rep than your typical set.',
  Hold: 'Same help for now. Get every set into the range.',
}

export function targetWhy(target: ExerciseTarget, bodyweight = false): string | null {
  if (target.isAssisted) {
    return target.reasonDetails?.includes('LoadReduced')
      ? 'More help for now, because two sessions in a row stayed under the range.'
      : (ASSISTED_WHY[target.reason] ?? null)
  }
  if (bodyweight && target.reason === 'NoHistory') {
    return BODYWEIGHT_FIRST_TIME
  }
  if (target.reason === 'Hold' && isHeldForReadiness(target)) {
    return null
  }
  if (target.reason === 'Hold' && target.confidenceReasons?.includes('LongBreak')) {
    return 'Welcome back. Start lighter and build up again.'
  }
  const why = Object.hasOwn(WHY, target.reason) ? WHY[target.reason](target) : null
  return why && target.reasonDetails?.includes('FlatWithoutEffort') ? `${why} ${FLAT_WITHOUT_EFFORT}` : why
}

const FATIGUE_LINES: [Modifier, string][] = [
  ['RisingLoad', 'Your training load this week is well above your usual week.'],
  ['RepeatedFailures', 'You reached your limit on this exercise several times lately.'],
]

function readinessLines(modifiers: Modifier[]): string[] {
  const lines: string[] = []
  const raised = modifiers.includes('ReadinessRaisedEffort')
  if (modifiers.includes('ReadinessHeldWeight')) {
    lines.push('The weight does not go up today.')
  } else if (modifiers.includes('ReadinessHeldReps')) {
    lines.push('No extra rep today.')
  } else if (modifiers.includes('ReadinessKeptStep')) {
    lines.push('The next step still fits today, so it stays.')
  }
  if (raised) {
    lines.push('Stop with more reps left.')
  }
  return lines
}

export function targetAdjustment(target: ExerciseTarget): TargetAdjustment | null {
  const modifiers = target.modifiers ?? []
  const readiness = readinessLines(modifiers)
  const fatigue = FATIGUE_LINES.filter(([modifier]) => modifiers.includes(modifier)).map(([, line]) => line)
  const ache = modifiers.includes('JointAcheHeldWeight') ? ['The weight stays while this exercise keeps hurting.'] : []
  const lines = [...readiness, ...ache, ...fatigue]
  if (lines.length === 0) {
    return null
  }
  const title = readiness.length > 0 ? 'Adjusted for low readiness' : ache.length > 0 ? 'Joint ache' : 'Recent fatigue'
  return { title, lines }
}

function effortTip(reasons: ConfidenceReason[]): string | undefined {
  if (reasons.length > 0 && reasons.every((reason) => reason === 'LimitedSessions')) {
    return undefined
  }
  return reasons.some((reason) => NEAR_LIMIT_REASONS.includes(reason)) ? NEAR_LIMIT_TIP : EFFORT_TIP
}

export function targetFooter(target: ExerciseTarget): TargetFooter | null {
  if (target.reason === 'NoHistory') {
    return { kind: 'note', lines: ['Rate each set after you log it. Later targets use your effort.'] }
  }
  if (target.weightKg === 0) {
    return {
      kind: 'note',
      lines: [
        'Bodyweight targets follow your reps, so there is no confidence level.',
        'Rating your sets shows when to hold.',
      ],
    }
  }
  const level = target.confidence
  if (!level) {
    return null
  }
  const reasons = target.confidenceReasons ?? []
  const reasonLine =
    level === 'High' ? CONFIDENT_LINE : CONFIDENCE_LINES.find(([reason]) => reasons.includes(reason))?.[1]
  const tip = level === 'High' || reasons.includes('RepsTooHighForEffort') ? undefined : effortTip(reasons)
  return {
    kind: 'confidence',
    level,
    strength: CONFIDENCE_STRENGTH[level],
    lines: [reasonLine, tip].filter((line) => line !== undefined),
  }
}
