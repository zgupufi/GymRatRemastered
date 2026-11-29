import { Minus, Plus } from 'lucide-react'
import { motion } from 'motion/react'
import { press, spring } from '../../lib/motion'
import { NumberInput } from '../ui/NumberInput'

interface ValueStepperProps {
  label: string
  suffix: string
  value: string
  placeholder: string
  decimal?: boolean
  decreaseLabel: string
  increaseLabel: string
  decreased: string | null
  increased: string | null
  onValueChange: (value: string) => void
  onStep: (value: string) => void
}

export function ValueStepper({
  label,
  suffix,
  value,
  placeholder,
  decimal = false,
  decreaseLabel,
  increaseLabel,
  decreased,
  increased,
  onValueChange,
  onStep,
}: ValueStepperProps) {
  const shown = value || placeholder
  return (
    <div className="stepper">
      <motion.button
        type="button"
        className="stepper__button"
        aria-label={decreaseLabel}
        disabled={decreased === null}
        whileTap={press}
        transition={spring}
        onClick={() => {
          if (decreased !== null) {
            onStep(decreased)
          }
        }}
      >
        <Minus size={22} aria-hidden="true" />
      </motion.button>
      <label className="stepper__field">
        <NumberInput
          aria-label={label}
          decimal={decimal}
          value={value}
          placeholder={placeholder}
          style={{ width: `${Math.max(shown.length, 1) + 1}ch` }}
          onValueChange={onValueChange}
        />
        <span aria-hidden="true">{suffix}</span>
      </label>
      <motion.button
        type="button"
        className="stepper__button"
        aria-label={increaseLabel}
        disabled={increased === null}
        whileTap={press}
        transition={spring}
        onClick={() => {
          if (increased !== null) {
            onStep(increased)
          }
        }}
      >
        <Plus size={22} aria-hidden="true" />
      </motion.button>
    </div>
  )
}
