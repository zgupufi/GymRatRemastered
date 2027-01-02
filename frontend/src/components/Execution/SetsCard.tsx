import { useEffect, useRef } from 'react'
import { Check, Minus, Plus } from 'lucide-react'
import { motion } from 'motion/react'
import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, SessionSet } from '../../api/sessions'
import { press, spring } from '../../lib/motion'
import { unitLabel } from '../../lib/weight'
import { NumberInput } from '../ui/NumberInput'
import { adviceMessage } from './adviceMessage'
import { EffortPicker } from './EffortPicker'
import { LoadAdvice } from './LoadAdvice'
import { earlyLimitSet, rulesRepsMin, setAdvice } from './setAdvice'
import { SetEditor } from './SetEditor'
import { earlierWeightFor, resolveValues, suggestionFor, warmupSets, weightStep, type SetValues } from './setEntry'
import { canRemoveLast, MAX_SETS, previousFor, type SetDraft } from './sets'

interface SetsCardProps {
  drafts: SetDraft[]
  previous: SessionSet[] | undefined
  target?: ExerciseTarget
  weightStepKg: number
  unit: WeightUnit
  bodyweight: boolean
  onChange: (index: number, patch: Partial<SetDraft>) => void
  onToggle: (index: number, values?: SetValues) => boolean
  onAdd: () => void
  onRemove: () => void
  onAnswerAdvice: (sourceIndex: number, weight: string, reps?: string) => void
}

export function SetsCard({
  drafts,
  previous,
  target,
  weightStepKg,
  unit,
  bodyweight,
  onChange,
  onToggle,
  onAdd,
  onRemove,
  onAnswerAdvice,
}: SetsCardProps) {
  const card = useRef<HTMLElement>(null)
  const toggled = useRef<number | null>(null)
  const firstOpen = drafts.findIndex((draft) => !draft.done)
  const lastLogged = drafts.map((draft) => draft.done).lastIndexOf(true)
  const step = weightStep(weightStepKg, unit)
  const flaggedSet = earlyLimitSet(drafts, target)
  const openDraft = drafts[firstOpen]
  const warmups = warmupSets(drafts, target, unit, bodyweight)
  const heaviestPreviousKg = Math.max(0, ...(previous ?? []).map((set) => set.weightKg))
  const openSuggestion = suggestionFor(
    target,
    previousFor(previous, firstOpen + 1),
    unit,
    bodyweight,
    earlierWeightFor(drafts, firstOpen, warmups),
    heaviestPreviousKg,
  )
  const advice = openDraft
    ? setAdvice(drafts, target, resolveValues(openDraft, openSuggestion).weight, unit, bodyweight)
    : null
  const message = advice && target ? adviceMessage(advice, rulesRepsMin(target), unit, bodyweight) : ''

  useEffect(() => {
    if (toggled.current === null) {
      return
    }
    card.current?.querySelector<HTMLElement>(`[data-set-toggle="${toggled.current}"]`)?.focus({ preventScroll: true })
    card.current?.querySelector('.set-editor__log')?.scrollIntoView?.({ block: 'nearest' })
    toggled.current = null
  }, [drafts])

  const toggle = (index: number, values?: SetValues) => {
    if (onToggle(index, values)) {
      toggled.current = index + 1
    }
  }

  const answer = (weight: string, reps?: string) => {
    toggled.current = firstOpen + 1
    onAnswerAdvice(firstOpen - 1, weight, reps)
  }

  return (
    <section ref={card} className="sets-card" aria-label="Sets">
      <div className="sets-card__columns" aria-hidden="true">
        <span>Set</span>
        <span>{unitLabel(unit)}</span>
        <span>Reps</span>
        <span />
      </div>
      {drafts.map((draft, index) => {
        const number = index + 1
        const suggestion = suggestionFor(
          target,
          previousFor(previous, number),
          unit,
          bodyweight,
          earlierWeightFor(drafts, index, warmups),
          heaviestPreviousKg,
        )
        if (index === firstOpen) {
          return (
            <SetEditor
              key={number}
              number={number}
              draft={draft}
              suggestion={suggestion}
              step={step}
              unit={unit}
              bodyweight={bodyweight}
              advice={
                advice ? (
                  <LoadAdvice advice={advice} message={message} unit={unit} bodyweight={bodyweight} onAnswer={answer} />
                ) : null
              }
              onChange={(patch) => onChange(index, patch)}
              onLog={(values) => toggle(index, values)}
            />
          )
        }
        const locked = drafts.slice(index + 1).some((later) => later.done)
        return (
          <div key={number} className={`sets-card__set${draft.done ? ' sets-card__set--done' : ''}`}>
            <div className={`sets-card__row${draft.done ? ' sets-card__row--done' : ''}`}>
              <span className="sets-card__number">{number}</span>
              <NumberInput
                aria-label={`Set ${number} weight`}
                decimal
                value={draft.weight}
                placeholder={suggestion.weight || '-'}
                disabled={draft.done}
                onValueChange={(weight) => onChange(index, { weight })}
              />
              <NumberInput
                aria-label={`Set ${number} reps`}
                value={draft.reps}
                placeholder={suggestion.reps || '-'}
                disabled={draft.done}
                onValueChange={(reps) => onChange(index, { reps })}
              />
              <motion.button
                type="button"
                className="sets-card__check"
                data-set-toggle={number}
                aria-label={draft.done ? `Undo set ${number}` : `Complete set ${number}`}
                aria-pressed={draft.done}
                disabled={!draft.done || locked}
                whileTap={press}
                transition={spring}
                onClick={() => toggle(index)}
              >
                <Check size={18} aria-hidden="true" />
              </motion.button>
            </div>
            {draft.done ? (
              <EffortPicker
                setNumber={number}
                value={draft.effort}
                collapsible
                openWhenUnrated={index === lastLogged}
                onChange={(effort) => onChange(index, { effort })}
              />
            ) : null}
          </div>
        )
      })}
      <p className="visually-hidden" role="status" aria-label="Load advice announcement">
        {message}
      </p>
      <div role="status">
        {flaggedSet === null ? null : (
          <p className="sets-card__flag">
            You reached your limit early, on set {flaggedSet}. This exercise is going harder than planned today.
          </p>
        )}
      </div>
      <div className="sets-card__actions">
        <button type="button" className="sets-card__action" disabled={drafts.length >= MAX_SETS} onClick={onAdd}>
          <Plus size={16} aria-hidden="true" />
          Add set
        </button>
        <button type="button" className="sets-card__action" disabled={!canRemoveLast(drafts)} onClick={onRemove}>
          <Minus size={16} aria-hidden="true" />
          Remove last
        </button>
      </div>
    </section>
  )
}
