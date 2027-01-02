import { Check } from 'lucide-react'
import { useContext } from 'react'
import { WeightUnit } from '../../api/auth'
import { AuthContext } from '../../auth/AuthContext'
import { useActiveWorkout } from '../ActiveWorkout/ActiveWorkoutContext'
import { ApiError } from '../../api/client'
import { DAY_NAMES } from '../../lib/dayNames'
import { CoachBasis } from './CoachBasis'
import { expiredExplanation } from './expiredExplanation'
import { stepAmount, stepUnit } from './stepLabel'
import { suggestionErrorMessage } from './suggestionErrors'
import type { ChatSuggestion, SuggestionAction } from './useChat'
import { useSuggestionResolve } from './useSuggestionResolve'

interface WorkoutProposalCardProps {
  suggestion: ChatSuggestion
  onResolve: (id: string, action: SuggestionAction) => Promise<void>
}

type ProposalExercise = ChatSuggestion['exercises'][number]

const GROUPS: { change: ProposalExercise['change']; label: string; mark: string }[] = [
  { change: 'Kept', label: 'Stays', mark: '' },
  { change: 'Removed', label: 'Removed', mark: '−' },
  { change: 'Added', label: 'Added', mark: '+' },
]

function plural(count: number, noun: string): string {
  return `${count} ${noun}${count === 1 ? '' : 's'}`
}

function joined(names: string[]): string {
  return names.length > 1 ? `${names.slice(0, -1).join(', ')} and ${names[names.length - 1]}` : (names[0] ?? '')
}

function scheduledDayNames(suggestion: ChatSuggestion): string[] {
  return [...suggestion.scheduledDays].sort((a, b) => a - b).flatMap((day) => DAY_NAMES[day - 1] ?? [])
}

function deletionMeta(suggestion: ChatSuggestion): string {
  const days = scheduledDayNames(suggestion)
  return [
    plural(suggestion.exercises.length, 'exercise'),
    days.length > 0 ? `scheduled on ${joined(days)}` : null,
    suggestion.sessionCount > 0 ? `used in ${plural(suggestion.sessionCount, 'session')}` : null,
  ]
    .filter(Boolean)
    .join(' · ')
}

function deletionNote(suggestion: ChatSuggestion): string {
  const days = scheduledDayNames(suggestion)
  const sessions = suggestion.sessionCount
  return [
    sessions === 1 ? 'Your past session stays in your history.' : null,
    sessions > 1 ? `Your ${sessions} past sessions stay in your history.` : null,
    days.length === 1 ? `${days[0]} will become a rest day in your split.` : null,
    days.length > 1 ? `${joined(days)} will become rest days in your split.` : null,
    'This cannot be undone.',
  ]
    .filter(Boolean)
    .join(' ')
}

function wasReordered(exercises: ProposalExercise[]): boolean {
  return exercises.some((exercise) => exercise.previousPosition != null)
}

function hasNewValues(exercise: ProposalExercise): boolean {
  return [
    exercise.previousTargetSets,
    exercise.previousRepsMin,
    exercise.previousRepsMax,
    exercise.previousWeightStepKg,
  ].some((previous) => previous != null)
}

function replacementMeta(exercises: ProposalExercise[]): string {
  const before = exercises.filter((exercise) => exercise.change !== 'Added').length
  const after = exercises.filter((exercise) => exercise.change !== 'Removed').length
  const reordered = wasReordered(exercises)
  const changed = exercises.filter(hasNewValues).length
  if (!reordered && changed > 0 && exercises.every((exercise) => exercise.change === 'Kept')) {
    return `Changes ${changed} of ${plural(after, 'exercise')}`
  }
  const verb = before === 1 ? 'becomes' : 'become'
  const count = before === after ? plural(after, 'exercise') : `${plural(before, 'exercise')} ${verb} ${after}`
  return ['Replaces the exercise list', count, reordered ? 'new order' : null].filter(Boolean).join(' · ')
}

function ordinal(position: number): string {
  const teen = position % 100 >= 11 && position % 100 <= 13
  const suffix = teen ? 'th' : (['th', 'st', 'nd', 'rd'][position % 10] ?? 'th')
  return `${position}${suffix}`
}

function repRange(min: number, max: number): string {
  return `${min}–${max}`
}

function ValueChange({ from, to }: { from: string | number; to: string | number }) {
  return (
    <>
      <span className="visually-hidden">from </span>
      <s>{from}</s>
      <span aria-hidden="true"> → </span>
      <span className="visually-hidden"> to </span>
      <strong>{to}</strong>
    </>
  )
}

function SetCount({ exercise }: { exercise: ProposalExercise }) {
  const sets = plural(exercise.targetSets, 'set')
  if (exercise.previousTargetSets == null) {
    return sets
  }
  return (
    <>
      <ValueChange from={exercise.previousTargetSets} to={exercise.targetSets} />
      {sets.slice(String(exercise.targetSets).length)}
    </>
  )
}

function valueDetails(exercise: ProposalExercise, unit: WeightUnit) {
  if (exercise.change === 'Added') {
    if (exercise.repsMin == null) {
      return []
    }
    return [
      <span key="reps">{repRange(exercise.repsMin, exercise.repsMax)} reps</span>,
      <span key="step">
        {stepAmount(exercise.weightStepKg, unit)} {stepUnit(unit)} step
      </span>,
    ]
  }
  const details = []
  if (exercise.previousRepsMin != null || exercise.previousRepsMax != null) {
    details.push(
      <span key="reps">
        Reps{' '}
        <ValueChange
          from={repRange(exercise.previousRepsMin ?? exercise.repsMin, exercise.previousRepsMax ?? exercise.repsMax)}
          to={repRange(exercise.repsMin, exercise.repsMax)}
        />
      </span>,
    )
  }
  if (exercise.previousWeightStepKg != null) {
    const from = stepAmount(exercise.previousWeightStepKg, unit)
    const to = stepAmount(exercise.weightStepKg, unit)
    if (from !== to) {
      details.push(
        <span key="step">
          Weight step <ValueChange from={from} to={to} /> {stepUnit(unit)}
        </span>,
      )
    }
  }
  return details
}

interface ExerciseRowsProps {
  exercises: ProposalExercise[]
  markOf?: (exercise: ProposalExercise) => string
  showValues?: boolean
  mixed?: boolean
}

function ExerciseRows({ exercises, markOf, showValues = false, mixed = false }: ExerciseRowsProps) {
  const unit = useContext(AuthContext)?.user?.weightUnit ?? WeightUnit.Kilograms
  return (
    <ul className="coach__proposal-rows">
      {exercises.map((exercise) => {
        const mark = markOf?.(exercise)
        const details = showValues && exercise.change !== 'Removed' ? valueDetails(exercise, unit) : []
        return (
          <li
            key={`${exercise.exerciseId}-${exercise.change}-${exercise.position}`}
            className={`coach__proposal-row coach__proposal-row--${exercise.change.toLowerCase()}${mark === undefined ? '' : ' coach__proposal-row--marked'}`}
          >
            <div className="coach__proposal-line">
              {mark === undefined ? null : (
                <span className="coach__proposal-mark" aria-hidden={Number(mark) > 0 ? undefined : true}>
                  {mark}
                </span>
              )}
              <span className="coach__proposal-label">
                {mixed && exercise.change === 'Added' ? <span className="visually-hidden">Added: </span> : null}
                {exercise.change === 'Removed' ? (
                  <s className="coach__proposal-name">{exercise.exerciseName}</s>
                ) : (
                  <span className="coach__proposal-name">{exercise.exerciseName}</span>
                )}
                {showValues && exercise.previousPosition != null ? (
                  <span className="coach__proposal-was">was {ordinal(exercise.previousPosition)}</span>
                ) : null}
              </span>
              <span className="coach__proposal-sets">
                <SetCount exercise={exercise} />
              </span>
            </div>
            {details.length > 0 ? <div className="coach__proposal-values">{details}</div> : null}
          </li>
        )
      })}
    </ul>
  )
}

function DeletionDetails({ suggestion }: { suggestion: ChatSuggestion }) {
  return (
    <>
      <p className="coach__proposal-meta">{deletionMeta(suggestion)}</p>
      {suggestion.exercises.length > 0 ? (
        <div className="coach__proposal-list">
          <ExerciseRows exercises={suggestion.exercises} />
        </div>
      ) : null}
      <p className="coach__proposal-note">{deletionNote(suggestion)}</p>
    </>
  )
}

function ExerciseGroup({ label, ...rows }: ExerciseRowsProps & { label: string }) {
  return rows.exercises.length > 0 ? (
    <div>
      <p className="coach__proposal-group">{label}</p>
      <ExerciseRows {...rows} />
    </div>
  ) : null
}

function ofChange(exercises: ProposalExercise[], change: ProposalExercise['change']): ProposalExercise[] {
  return exercises.filter((exercise) => exercise.change === change)
}

function ReplacementList({ exercises }: { exercises: ProposalExercise[] }) {
  if (wasReordered(exercises)) {
    const next = exercises.filter((exercise) => exercise.change !== 'Removed').sort((a, b) => a.position - b.position)
    return (
      <>
        <ExerciseGroup
          label="New order"
          exercises={next}
          markOf={(exercise) => (exercise.change === 'Added' ? '+' : String(exercise.position))}
          showValues
          mixed
        />
        <ExerciseGroup label="Removed" exercises={ofChange(exercises, 'Removed')} markOf={() => '−'} />
      </>
    )
  }
  if (exercises.every((exercise) => exercise.change === 'Kept')) {
    return <ExerciseRows exercises={exercises} showValues />
  }
  return GROUPS.map((group) => (
    <ExerciseGroup
      key={group.change}
      label={group.label}
      exercises={ofChange(exercises, group.change)}
      markOf={() => group.mark}
      showValues
    />
  ))
}

function ReplacementDetails({ suggestion }: { suggestion: ChatSuggestion }) {
  return (
    <>
      <p className="coach__proposal-meta">{replacementMeta(suggestion.exercises)}</p>
      <div className="coach__proposal-list">
        <ReplacementList exercises={suggestion.exercises} />
      </div>
      {suggestion.exercises.some((exercise) => exercise.change === 'Removed') ? (
        <p className="coach__proposal-note">Logged sets for the removed exercises stay in your history.</p>
      ) : null}
      <CoachBasis suggestion={suggestion} />
    </>
  )
}

function resolvedLabel(suggestion: ChatSuggestion): string {
  if (suggestion.status === 'Applied') {
    return suggestion.kind === 'DeleteWorkout' ? 'Deleted' : 'Applied'
  }
  return suggestion.status === 'Dismissed' ? 'Not applied' : 'No longer available'
}

export function WorkoutProposalCard({ suggestion, onResolve }: WorkoutProposalCardProps) {
  const isDeletion = suggestion.kind === 'DeleteWorkout'
  const name = suggestion.workoutName
  const pending = suggestion.status === 'Pending'
  const { busy, error, resolve, cardRef } = useSuggestionResolve(suggestion, onResolve, (caught, action) => {
    if (action === 'apply' && caught instanceof ApiError && caught.status === 0) {
      const attempted = isDeletion ? `delete ${name}` : `apply the change to ${name}`
      return `Could not ${attempted}. Check your connection and try again.`
    }
    return suggestionErrorMessage(caught, suggestion)
  })
  const activeWorkout = useActiveWorkout()
  const runningNow =
    isDeletion && activeWorkout.status === 'active' && activeWorkout.workout.id === suggestion.workoutId
  const deleteBlocked = isDeletion && (activeWorkout.status === 'loading' || runningNow)
  const deleteLabel = busy === 'apply' ? 'Deleting…' : 'Delete workout'
  const applyLabel = busy === 'apply' ? 'Applying…' : 'Apply'

  return (
    <section
      ref={cardRef}
      tabIndex={-1}
      className={`coach__proposal coach__proposal--${suggestion.status.toLowerCase()}${isDeletion ? ' coach__proposal--deletion' : ''}`}
      aria-label={`${isDeletion ? 'Proposed deletion' : 'Proposed change'} for ${name}`}
    >
      <p className="coach__proposal-eyebrow">
        {isDeletion ? (pending ? 'Proposed deletion' : 'Deletion') : 'Proposed change'}
      </p>
      <p className="coach__proposal-title">{name}</p>
      {pending ? (
        <>
          {isDeletion ? <DeletionDetails suggestion={suggestion} /> : <ReplacementDetails suggestion={suggestion} />}
          {runningNow ? (
            <p className="coach__proposal-note">
              You are doing this workout right now. Finish it first, then delete it.
            </p>
          ) : null}
          <div className="coach__proposal-actions">
            <button
              type="button"
              className="coach__proposal-dismiss"
              disabled={busy !== null}
              onClick={() => void resolve('dismiss')}
            >
              {isDeletion ? 'Keep it' : 'Not now'}
            </button>
            <button
              type="button"
              className="coach__proposal-apply"
              disabled={busy !== null || deleteBlocked}
              onClick={() => void resolve('apply')}
            >
              {isDeletion ? deleteLabel : applyLabel}
            </button>
          </div>
          {error ? (
            <p className="coach__proposal-error" role="alert">
              {error}
            </p>
          ) : null}
        </>
      ) : (
        <>
          <p className="coach__proposal-status">
            {suggestion.status === 'Applied' ? <Check size={13} strokeWidth={3} aria-hidden="true" /> : null}
            {resolvedLabel(suggestion)}
          </p>
          {suggestion.status === 'Expired' ? (
            <p className="coach__proposal-stale">{expiredExplanation(suggestion)}</p>
          ) : null}
        </>
      )}
    </section>
  )
}
