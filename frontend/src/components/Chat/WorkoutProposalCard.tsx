import { Check } from 'lucide-react'
import { ApiError } from '../../api/client'
import { DAY_NAMES } from '../../lib/dayNames'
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

function replacementMeta(exercises: ProposalExercise[]): string {
  const before = exercises.filter((exercise) => exercise.change !== 'Added').length
  const after = exercises.filter((exercise) => exercise.change !== 'Removed').length
  const verb = before === 1 ? 'becomes' : 'become'
  const count = before === after ? plural(after, 'exercise') : `${plural(before, 'exercise')} ${verb} ${after}`
  return `Replaces the exercise list · ${count}`
}

function setsLabel(exercise: ProposalExercise): string {
  const sets = plural(exercise.targetSets, 'set')
  return exercise.previousTargetSets === null ? sets : `${exercise.previousTargetSets} → ${sets}`
}

function ExerciseRows({ exercises, mark }: { exercises: ProposalExercise[]; mark?: string }) {
  return (
    <ul className="coach__proposal-rows">
      {exercises.map((exercise) => (
        <li
          key={exercise.exerciseId}
          className={`coach__proposal-row coach__proposal-row--${exercise.change.toLowerCase()}`}
        >
          {mark === undefined ? null : (
            <span className="coach__proposal-mark" aria-hidden="true">
              {mark}
            </span>
          )}
          {exercise.change === 'Removed' ? (
            <s className="coach__proposal-name">{exercise.exerciseName}</s>
          ) : (
            <span className="coach__proposal-name">{exercise.exerciseName}</span>
          )}
          <span className="coach__proposal-sets">{setsLabel(exercise)}</span>
        </li>
      ))}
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

function ReplacementDetails({ suggestion }: { suggestion: ChatSuggestion }) {
  return (
    <>
      <p className="coach__proposal-meta">{replacementMeta(suggestion.exercises)}</p>
      <div className="coach__proposal-list">
        {GROUPS.map((group) => {
          const exercises = suggestion.exercises.filter((exercise) => exercise.change === group.change)
          return exercises.length > 0 ? (
            <div key={group.change}>
              <p className="coach__proposal-group">{group.label}</p>
              <ExerciseRows exercises={exercises} mark={group.mark} />
            </div>
          ) : null
        })}
      </div>
      {suggestion.exercises.some((exercise) => exercise.change === 'Removed') ? (
        <p className="coach__proposal-note">Logged sets for the removed exercises stay in your history.</p>
      ) : null}
    </>
  )
}

function resolvedLabel(suggestion: ChatSuggestion): string {
  if (suggestion.status === 'Applied') {
    return suggestion.kind === 'DeleteWorkout' ? 'Deleted' : 'Applied'
  }
  return suggestion.status === 'Dismissed' ? 'Not applied' : 'No longer available'
}

function expiredExplanation(suggestion: ChatSuggestion): string {
  if (suggestion.workoutDeleted) {
    return `${suggestion.workoutName} was deleted.`
  }
  const retry = 'Ask the coach again to get an up to date proposal.'
  return suggestion.editedSinceProposed
    ? `${suggestion.workoutName} was edited after this was suggested. ${retry}`
    : retry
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
    return suggestionErrorMessage(caught)
  })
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
              disabled={busy !== null}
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
