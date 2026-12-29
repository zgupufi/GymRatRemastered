import { useState } from 'react'
import { effortLabel, EFFORT_OPTIONS } from './sets'

interface EffortPickerProps {
  setNumber: number
  value: number | null
  onChange: (value: number | null) => void
  collapsible?: boolean
  openWhenUnrated?: boolean
}

export function EffortPicker({
  setNumber,
  value,
  onChange,
  collapsible = false,
  openWhenUnrated = false,
}: EffortPickerProps) {
  const [expanded, setExpanded] = useState(false)
  const label = effortLabel(value)
  const showSummary = collapsible && !expanded && !(openWhenUnrated && value === null)
  if (showSummary) {
    return (
      <button
        type="button"
        className="sets-card__effort-summary"
        aria-label={label ? `Effort for set ${setNumber}: ${label}. Change` : `Rate effort for set ${setNumber}`}
        onClick={() => setExpanded(true)}
      >
        {label ? `Effort: ${label}` : 'Rate effort'}
      </button>
    )
  }
  return (
    <div className="sets-card__effort" role="group" aria-label={`Effort for set ${setNumber}`}>
      <small aria-hidden="true">Effort</small>
      {EFFORT_OPTIONS.map((option) => (
        <button
          key={option.value}
          type="button"
          className="sets-card__effort-option"
          aria-pressed={value === option.value}
          onClick={() => {
            setExpanded(false)
            onChange(value === option.value ? null : option.value)
          }}
        >
          {option.label}
        </button>
      ))}
    </div>
  )
}
