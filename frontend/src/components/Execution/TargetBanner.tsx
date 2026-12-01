import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, ProgressionReason } from '../../api/sessions'
import { displayWeight, unitLabel } from '../../lib/weight'
import { effortZoneLabel, type EffortZone } from '../Workouts/effortZones'
import { targetFooter, targetWhy, type TargetFooter } from './targetExplanation'

interface TargetBannerProps {
  target: ExerciseTarget
  effort: EffortZone
  unit: WeightUnit
  onUse: () => void
}

const REASON_LABELS: Record<ProgressionReason, string> = {
  NoHistory: 'First time',
  IncreaseWeight: 'New weight',
  AddRep: 'Add a rep',
  Hold: 'Hold',
  Stalled: 'Stalled',
}

function formatWeight(weightKg: number, unit: WeightUnit): string {
  return weightKg === 0 ? 'Bodyweight' : `${displayWeight(weightKg, unit)} ${unitLabel(unit).toLowerCase()}`
}

function Footer({ footer }: { footer: TargetFooter }) {
  return (
    <div className="target-banner__footer">
      {footer.kind === 'confidence' ? (
        <p className="target-banner__confidence">
          <span className="target-banner__meter" aria-hidden="true">
            {[1, 2, 3].map((bar) => (
              <i key={bar} className={bar <= footer.strength ? 'is-on' : undefined} />
            ))}
          </span>
          {footer.level} confidence
        </p>
      ) : null}
      {footer.lines.map((line) => (
        <p key={line}>{line}</p>
      ))}
    </div>
  )
}

export function TargetBanner({ target, effort, unit, onUse }: TargetBannerProps) {
  const reason: ProgressionReason = target.reason in REASON_LABELS ? target.reason : 'AddRep'
  const hasWeight = typeof target.weightKg === 'number'
  const why = targetWhy(target)
  const footer = targetFooter(target)

  return (
    <section className={`target-banner target-banner--${reason.toLowerCase()}`} aria-label="Today's target">
      <div className="target-banner__main">
        <div className="target-banner__text">
          <small>
            Today's target <span className="target-banner__chip">{REASON_LABELS[reason]}</span>
          </small>
          <strong>
            {typeof target.weightKg === 'number'
              ? `${formatWeight(target.weightKg, unit)} × ${target.reps}`
              : `Pick a weight, aim for ${target.repsMin}–${target.repsMax}`}
          </strong>
        </div>
        {hasWeight ? (
          <button type="button" className="target-banner__use" onClick={onUse}>
            Use target
          </button>
        ) : null}
      </div>
      <div className="target-banner__meta">
        <p>Target effort: {effortZoneLabel(effort)}</p>
        {typeof target.lastWeightKg === 'number' ? (
          <p>
            Last time {formatWeight(target.lastWeightKg, unit)} × {(target.lastReps ?? []).join(', ')}
          </p>
        ) : null}
      </div>
      {why ? <p className="target-banner__why">{why}</p> : null}
      {footer ? <Footer footer={footer} /> : null}
    </section>
  )
}
