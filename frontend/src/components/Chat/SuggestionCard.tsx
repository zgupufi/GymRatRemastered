import { Check } from 'lucide-react'
import { useContext } from 'react'
import { WeightUnit } from '../../api/auth'
import type { CoachSuggestion } from '../../api/coach'
import { AuthContext } from '../../auth/AuthContext'
import { offerPrescription } from '../Deload/deloadText'
import { effortZoneLabel } from '../Workouts/effortZones'
import { CoachBasis } from './CoachBasis'
import { expiredExplanation } from './expiredExplanation'
import { stepLabel } from './stepLabel'
import { suggestionErrorMessage } from './suggestionErrors'
import { isWorkoutProposal } from './suggestionKind'
import type { ChatSuggestion, SuggestionAction } from './useChat'
import { useSuggestionResolve } from './useSuggestionResolve'
import { WorkoutProposalCard } from './WorkoutProposalCard'

interface SuggestionCardProps {
  suggestion: ChatSuggestion
  onResolve: (id: string, action: SuggestionAction) => Promise<void>
}

interface Change {
  label: string
  from?: string
  to: string
}

interface CardText {
  title: string
  apply: string
  applying: string
  note?: string
}

const CHANGE_TEXT: CardText = { title: 'Suggested change', apply: 'Apply', applying: 'Applying…' }

const KIND_TEXT: Partial<Record<CoachSuggestion['kind'], CardText>> = {
  SwapExercise: {
    title: 'Suggested swap',
    apply: 'Swap',
    applying: 'Swapping…',
    note: 'Sets, reps and target effort stay. Logged sets stay in your history.',
  },
  Deload: {
    title: 'Suggested deload',
    apply: 'Start deload',
    applying: 'Starting…',
    note: 'Your saved workout does not change.',
  },
}

function deloadChanges(suggestion: CoachSuggestion, unit: WeightUnit): Change[] {
  const offer = suggestion.evidence?.deload
  return offer
    ? [
        { label: 'For one week', to: offerPrescription(offer, unit) },
        { label: 'Target effort', to: effortZoneLabel(offer) },
      ]
    : []
}

function effortChange(suggestion: CoachSuggestion): Change[] {
  const { currentRirMin, currentRirMax } = suggestion
  if (typeof currentRirMin !== 'number' || typeof currentRirMax !== 'number') {
    return []
  }
  const rirMin = suggestion.rirMin ?? currentRirMin
  const rirMax = suggestion.rirMax ?? currentRirMax
  return rirMin === currentRirMin && rirMax === currentRirMax
    ? []
    : [
        {
          label: 'Target effort',
          from: effortZoneLabel({ rirMin: currentRirMin, rirMax: currentRirMax }),
          to: effortZoneLabel({ rirMin, rirMax }),
        },
      ]
}

function changesOf(suggestion: CoachSuggestion, unit: WeightUnit): Change[] {
  if (suggestion.kind === 'Deload') {
    return deloadChanges(suggestion, unit)
  }
  const changes: Change[] = []
  if (suggestion.kind === 'SwapExercise') {
    changes.push({ label: 'Exercise', from: suggestion.exerciseName, to: suggestion.newExerciseName ?? '' })
  }
  if (suggestion.targetSets !== null && suggestion.targetSets !== suggestion.currentTargetSets) {
    changes.push({ label: 'Sets', from: String(suggestion.currentTargetSets), to: String(suggestion.targetSets) })
  }
  const repsMin = suggestion.repsMin ?? suggestion.currentRepsMin
  const repsMax = suggestion.repsMax ?? suggestion.currentRepsMax
  if (repsMin !== suggestion.currentRepsMin || repsMax !== suggestion.currentRepsMax) {
    changes.push({
      label: 'Reps',
      from: `${suggestion.currentRepsMin}–${suggestion.currentRepsMax}`,
      to: `${repsMin}–${repsMax}`,
    })
  }
  if (
    suggestion.kind !== 'SwapExercise' &&
    suggestion.weightStepKg !== null &&
    suggestion.currentWeightStepKg !== null &&
    suggestion.weightStepKg !== suggestion.currentWeightStepKg
  ) {
    const from = stepLabel(suggestion.currentWeightStepKg, unit)
    const to = stepLabel(suggestion.weightStepKg, unit)
    if (from !== to) {
      changes.push({ label: 'Step', from, to })
    }
  }
  return [...changes, ...effortChange(suggestion)]
}

const RESOLVED_TEXT: Record<Exclude<CoachSuggestion['status'], 'Pending'>, string> = {
  Applied: 'Applied',
  Dismissed: 'Dismissed',
  Expired: 'No longer available',
}

const STATUSES: CoachSuggestion['status'][] = ['Pending', 'Applied', 'Dismissed', 'Expired']

export function SuggestionCard({ suggestion: raw, onResolve }: SuggestionCardProps) {
  const suggestion = STATUSES.includes(raw.status) ? raw : { ...raw, status: 'Expired' as const }

  return isWorkoutProposal(suggestion) ? (
    <WorkoutProposalCard suggestion={suggestion} onResolve={onResolve} />
  ) : (
    <ExerciseChangeCard suggestion={suggestion} onResolve={onResolve} />
  )
}

function ExerciseChangeCard({ suggestion, onResolve }: SuggestionCardProps) {
  const { busy, error, resolve, cardRef } = useSuggestionResolve(suggestion, onResolve, (caught) =>
    suggestionErrorMessage(caught, suggestion),
  )
  const title = `${suggestion.exerciseName} · ${suggestion.workoutName}`
  const text = KIND_TEXT[suggestion.kind] ?? CHANGE_TEXT
  const unit = useContext(AuthContext)?.user?.weightUnit ?? WeightUnit.Kilograms

  return (
    <section
      ref={cardRef}
      tabIndex={-1}
      className={`coach__suggestion coach__suggestion--${suggestion.status.toLowerCase()}`}
      aria-label={`${text.title} for ${title}`}
    >
      {suggestion.status === 'Pending' ? <p className="coach__suggestion-eyebrow">{text.title}</p> : null}
      <p className="coach__suggestion-title">{title}</p>
      {suggestion.status === 'Pending' ? (
        <>
          <dl className="coach__suggestion-changes">
            {changesOf(suggestion, unit).map((change) => (
              <div key={change.label}>
                <dt>{change.label}</dt>
                <dd>
                  {change.from === undefined ? null : (
                    <>
                      <s>{change.from}</s> →{' '}
                    </>
                  )}
                  <strong>{change.to}</strong>
                </dd>
              </div>
            ))}
          </dl>
          {text.note ? <p className="coach__suggestion-note">{text.note}</p> : null}
          <CoachBasis suggestion={suggestion} />
          <p className="coach__suggestion-why">{suggestion.rationale}</p>
          {error ? (
            <p className="coach__suggestion-error" role="alert">
              {error}
            </p>
          ) : null}
          <div className="coach__suggestion-actions">
            <button
              type="button"
              className="coach__suggestion-apply"
              disabled={busy !== null}
              onClick={() => void resolve('apply')}
            >
              {busy === 'apply' ? text.applying : text.apply}
            </button>
            <button
              type="button"
              className="coach__suggestion-dismiss"
              disabled={busy !== null}
              onClick={() => void resolve('dismiss')}
            >
              Not now
            </button>
          </div>
        </>
      ) : (
        <>
          <p className="coach__suggestion-resolved">
            {suggestion.status === 'Applied' ? <Check size={13} strokeWidth={3} aria-hidden="true" /> : null}
            {RESOLVED_TEXT[suggestion.status]}
          </p>
          {suggestion.status === 'Expired' ? (
            <p className="coach__suggestion-note">
              {suggestion.outdated
                ? 'Your training changed after this was suggested. Ask the coach again.'
                : expiredExplanation(suggestion)}
            </p>
          ) : null}
        </>
      )}
    </section>
  )
}
