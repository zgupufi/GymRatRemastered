import { useEffect, useRef, useState } from 'react'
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
  const focusNext = useRef<'options' | 'summary' | null>(null)
  const group = useRef<HTMLDivElement>(null)
  const summary = useRef<HTMLButtonElement>(null)
  const label = effortLabel(value)
  const showSummary = collapsible && !expanded && !(openWhenUnrated && value === null)

  useEffect(() => {
    if (focusNext.current === 'options') {
      group.current?.querySelector('button')?.focus()
    } else if (focusNext.current === 'summary') {
      summary.current?.focus()
    }
    focusNext.current = null
  })

  if (showSummary) {
    return (
      <button
        ref={summary}
        type="button"
        className="sets-card__effort-summary"
        aria-label={label ? `Effort: ${label}, set ${setNumber}` : `Rate effort, set ${setNumber}`}
        onClick={() => {
          focusNext.current = 'options'
          setExpanded(true)
        }}
      >
        {label ? `Effort: ${label}` : 'Rate effort'}
      </button>
    )
  }
  return (
    <div ref={group} className="sets-card__effort" role="group" aria-label={`Effort for set ${setNumber}`}>
      <small aria-hidden="true">Effort</small>
      {EFFORT_OPTIONS.map((option) => (
        <button
          key={option.value}
          type="button"
          className="sets-card__effort-option"
          aria-pressed={value === option.value}
          onClick={() => {
            if (collapsible) {
              focusNext.current = 'summary'
            }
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
