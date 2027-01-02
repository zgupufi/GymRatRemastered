import { useState, type ReactNode } from 'react'
import { Check } from 'lucide-react'
import { motion } from 'motion/react'
import type { WeightUnit } from '../../api/auth'
import { press, spring } from '../../lib/motion'
import { unitLabel } from '../../lib/weight'
import { EffortPicker } from './EffortPicker'
import { logLabel, resolveValues, stepReps, stepWeight, type SetSuggestion, type SetValues } from './setEntry'
import { isValidDraft, type SetDraft } from './sets'
import { ValueStepper } from './ValueStepper'

interface SetEditorProps {
  number: number
  draft: SetDraft
  suggestion: SetSuggestion
  step: number
  unit: WeightUnit
  bodyweight: boolean
  advice?: ReactNode
  onChange: (patch: Partial<SetDraft>) => void
  onLog: (values: SetValues) => void
}

export function SetEditor({
  number,
  draft,
  suggestion,
  step,
  unit,
  bodyweight,
  advice,
  onChange,
  onLog,
}: SetEditorProps) {
  const values = resolveValues(draft, suggestion)
  const valid = isValidDraft({ ...draft, ...values }, unit)
  const unitName = unitLabel(unit).toLowerCase()
  const [announcement, setAnnouncement] = useState('')
  const stepTo = (patch: Partial<SetDraft>, spoken: string) => {
    onChange(patch)
    setAnnouncement(spoken)
  }
  return (
    <div className="sets-card__set sets-card__set--current" role="group" aria-label={`Set ${number}`}>
      <div className="set-editor__head">
        <strong aria-hidden="true">Set {number}</strong>
        {suggestion.source ? <span>{suggestion.source}</span> : null}
      </div>
      {advice}
      <ValueStepper
        label={`Set ${number} weight`}
        suffix={bodyweight ? `${unitName} added` : unitName}
        decimal
        value={draft.weight}
        placeholder={suggestion.weight || '-'}
        decreaseLabel={`Decrease set ${number} weight by ${step} ${unitName}`}
        increaseLabel={`Increase set ${number} weight by ${step} ${unitName}`}
        decreased={stepWeight(values.weight, -1, step, unit)}
        increased={stepWeight(values.weight, 1, step, unit)}
        onValueChange={(weight) => onChange({ weight })}
        onStep={(weight) => stepTo({ weight }, `Set ${number} weight ${weight} ${unitName}`)}
      />
      <ValueStepper
        label={`Set ${number} reps`}
        suffix="reps"
        value={draft.reps}
        placeholder={suggestion.reps || '-'}
        decreaseLabel={`Decrease set ${number} reps`}
        increaseLabel={`Increase set ${number} reps`}
        decreased={stepReps(values.reps, -1)}
        increased={stepReps(values.reps, 1)}
        onValueChange={(reps) => onChange({ reps })}
        onStep={(reps) => stepTo({ reps }, `Set ${number} reps ${reps}`)}
      />
      <p className="visually-hidden" aria-live="polite">
        {announcement}
      </p>
      <EffortPicker setNumber={number} value={draft.effort} onChange={(effort) => onChange({ effort })} />
      <motion.button
        type="button"
        className="set-editor__log"
        data-set-toggle={number}
        disabled={!valid}
        whileTap={press}
        transition={spring}
        onClick={() => onLog(values)}
      >
        <Check size={20} aria-hidden="true" />
        {logLabel(values, valid, unit, bodyweight)}
      </motion.button>
    </div>
  )
}
