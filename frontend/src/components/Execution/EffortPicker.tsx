import { EFFORT_OPTIONS } from './sets'

interface EffortPickerProps {
  setNumber: number
  value: number | null
  onChange: (value: number | null) => void
}

export function EffortPicker({ setNumber, value, onChange }: EffortPickerProps) {
  return (
    <div className="sets-card__effort" role="group" aria-label={`Effort for set ${setNumber}`}>
      <small aria-hidden="true">Effort</small>
      {EFFORT_OPTIONS.map((option) => (
        <button
          key={option.value}
          type="button"
          className="sets-card__effort-option"
          aria-pressed={value === option.value}
          onClick={() => onChange(value === option.value ? null : option.value)}
        >
          {option.label}
        </button>
      ))}
    </div>
  )
}
