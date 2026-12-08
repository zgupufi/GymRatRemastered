import { useRef } from 'react'
import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, ProgressionReason } from '../../api/sessions'
import { displayWeight, unitLabel } from '../../lib/weight'
import { DeloadOfferCard } from '../Deload/DeloadOfferCard'
import { effortZoneLabel, type EffortZone } from '../Workouts/effortZones'
import {
  hasFewerSets,
  reliefNote,
  setCountLabel,
  targetAdjustment,
  targetFooter,
  targetWhy,
  type TargetAdjustment,
  type TargetFooter,
} from './targetExplanation'

interface TargetBannerProps {
  target: ExerciseTarget
  effort: EffortZone
  unit: WeightUnit
  bodyweight: boolean
  setCount: number
  onUse: () => void
  onRestoreSets: (count: number) => void
  deloadBusy: boolean
  onAcceptDeload: () => void
  onDeclineDeload: () => void
  onEndDeload: () => void
}

const REASON_LABELS: Record<ProgressionReason, string> = {
  NoHistory: 'First time',
  IncreaseWeight: 'New weight',
  AddRep: 'Add a rep',
  Hold: 'Hold',
  Stalled: 'Stalled',
  ReducedVolume: 'Fewer sets',
  ReducedLoadAndVolume: 'Lighter day',
  Deload: 'Deload',
}

function formatWeight(weightKg: number, unit: WeightUnit, bodyweight: boolean): string {
  const load = `${displayWeight(weightKg, unit)} ${unitLabel(unit).toLowerCase()}`
  if (weightKg === 0) {
    return 'Bodyweight'
  }
  return bodyweight ? `Bodyweight + ${load}` : load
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

function Adjustment({ adjustment }: { adjustment: TargetAdjustment }) {
  return (
    <div className="target-banner__adjustment">
      <strong>{adjustment.title}</strong>
      {adjustment.lines.map((line) => (
        <p key={line}>{line}</p>
      ))}
    </div>
  )
}

type ReliefProps = Pick<TargetBannerProps, 'target' | 'setCount' | 'onRestoreSets' | 'deloadBusy' | 'onEndDeload'>

function Relief({ target, setCount, onRestoreSets, deloadBusy, onEndDeload }: ReliefProps) {
  const text = useRef<HTMLParagraphElement>(null)
  const note = reliefNote(target)
  if (!note) {
    return null
  }
  const planned = hasFewerSets(target) ? target.plannedSets : null
  const restore =
    typeof planned === 'number' && setCount < planned ? (
      <button
        type="button"
        className={target.deload ? undefined : 'target-banner__restore'}
        onClick={() => {
          onRestoreSets(planned)
          text.current?.focus({ preventScroll: true })
        }}
      >
        Do all {setCountLabel(planned)}
      </button>
    ) : null
  return (
    <div className={`target-banner__relief${target.deload ? ' target-banner__relief--stacked' : ''}`}>
      <p ref={text} tabIndex={-1}>
        {note}
      </p>
      {target.deload ? (
        <div className="deload-actions">
          {restore}
          <button type="button" disabled={deloadBusy} onClick={onEndDeload}>
            End deload
          </button>
        </div>
      ) : (
        restore
      )}
    </div>
  )
}

export function TargetBanner({
  target,
  effort,
  unit,
  bodyweight,
  setCount,
  onUse,
  onRestoreSets,
  deloadBusy,
  onAcceptDeload,
  onDeclineDeload,
  onEndDeload,
}: TargetBannerProps) {
  const reason: ProgressionReason = target.reason in REASON_LABELS ? target.reason : 'AddRep'
  const hasWeight = typeof target.weightKg === 'number'
  const why = targetWhy(target, bodyweight)
  const footer = targetFooter(target)
  const adjustment = targetAdjustment(target)
  const sets = hasFewerSets(target) ? ` · ${setCountLabel(target.sets)}` : ''
  const rirMin = target.deload?.rirMin ?? target.adjustedRirMin
  const rirMax = target.deload?.rirMax ?? target.adjustedRirMax
  const zone = typeof rirMin === 'number' && typeof rirMax === 'number' ? { rirMin, rirMax } : effort

  return (
    <section className={`target-banner target-banner--${reason.toLowerCase()}`} aria-label="Today's target">
      <div className="target-banner__main">
        <div className="target-banner__text">
          <small>
            Today's target <span className="target-banner__chip">{REASON_LABELS[reason]}</span>
          </small>
          <strong>
            {typeof target.weightKg === 'number'
              ? `${formatWeight(target.weightKg, unit, bodyweight)} × ${target.reps}${sets}`
              : `${bodyweight ? 'Bodyweight' : 'Pick a weight'}, aim for ${target.repsMin}–${target.repsMax}`}
          </strong>
        </div>
        {hasWeight ? (
          <button type="button" className="target-banner__use" onClick={onUse}>
            Use target
          </button>
        ) : null}
      </div>
      <div className="target-banner__meta">
        <p>Target effort: {effortZoneLabel(zone)}</p>
        {typeof target.lastWeightKg === 'number' ? (
          <p>
            Last time {formatWeight(target.lastWeightKg, unit, bodyweight)} × {(target.lastReps ?? []).join(', ')}
          </p>
        ) : null}
      </div>
      {why ? <p className="target-banner__why">{why}</p> : null}
      {adjustment ? <Adjustment adjustment={adjustment} /> : null}
      {footer ? <Footer footer={footer} /> : null}
      <Relief
        target={target}
        setCount={setCount}
        onRestoreSets={onRestoreSets}
        deloadBusy={deloadBusy}
        onEndDeload={onEndDeload}
      />
      {target.deloadOffer ? (
        <DeloadOfferCard
          offer={target.deloadOffer}
          unit={unit}
          busy={deloadBusy}
          onAccept={onAcceptDeload}
          onDecline={onDeclineDeload}
        />
      ) : null}
    </section>
  )
}
