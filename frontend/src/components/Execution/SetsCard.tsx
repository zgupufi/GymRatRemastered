import { useEffect, useRef } from 'react'
import { Check, Minus, Plus } from 'lucide-react'
import { motion } from 'motion/react'
import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, SessionSet } from '../../api/sessions'
import { press, spring } from '../../lib/motion'
import { unitLabel } from '../../lib/weight'
import { NumberInput } from '../ui/NumberInput'
import { EffortPicker } from './EffortPicker'
import { SetEditor } from './SetEditor'
import { suggestionFor, weightStep, type SetValues } from './setEntry'
import { canRemoveLast, MAX_SETS, previousFor, type SetDraft } from './sets'

interface SetsCardProps {
  drafts: SetDraft[]
  previous: SessionSet[] | undefined
  target?: ExerciseTarget
  weightStepKg: number
  unit: WeightUnit
  onChange: (index: number, patch: Partial<SetDraft>) => void
  onToggle: (index: number, values?: SetValues) => boolean
  onAdd: () => void
  onRemove: () => void
}

export function SetsCard({
  drafts,
  previous,
  target,
  weightStepKg,
  unit,
  onChange,
  onToggle,
  onAdd,
  onRemove,
}: SetsCardProps) {
  const card = useRef<HTMLElement>(null)
  const toggled = useRef<number | null>(null)
  const firstOpen = drafts.findIndex((draft) => !draft.done)
  const step = weightStep(weightStepKg, unit)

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
        const suggestion = suggestionFor(target, previousFor(previous, number), unit)
        if (index === firstOpen) {
          return (
            <SetEditor
              key={number}
              number={number}
              draft={draft}
              suggestion={suggestion}
              step={step}
              unit={unit}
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
                onChange={(effort) => onChange(index, { effort })}
              />
            ) : null}
          </div>
        )
      })}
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
