import type { KeyboardEvent } from 'react'
import './SegmentedControl.css'

interface Option<T extends string> {
  value: T
  label: string
}

interface SegmentedControlProps<T extends string> {
  label: string
  options: Option<T>[]
  value: T
  onChange: (value: T) => void
  wide?: boolean
}

export function SegmentedControl<T extends string>({
  label,
  options,
  value,
  onChange,
  wide,
}: SegmentedControlProps<T>) {
  const selected = options.findIndex((option) => option.value === value)
  const tabStop = Math.max(0, selected)

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const count = options.length
    const targets: Record<string, number> = {
      ArrowRight: (index + 1) % count,
      ArrowDown: (index + 1) % count,
      ArrowLeft: (index - 1 + count) % count,
      ArrowUp: (index - 1 + count) % count,
      Home: 0,
      End: count - 1,
    }
    const target = targets[event.key]
    if (target === undefined) {
      return
    }
    event.preventDefault()
    event.currentTarget.parentElement?.querySelectorAll<HTMLElement>('[role="radio"]')[target]?.focus()
    onChange(options[target].value)
  }

  return (
    <div className={`segmented${wide ? ' segmented--wide' : ''}`} role="radiogroup" aria-label={label}>
      {options.map((option, index) => (
        <button
          key={option.value}
          type="button"
          role="radio"
          aria-checked={option.value === value}
          tabIndex={index === tabStop ? 0 : -1}
          className={`segmented__option${option.value === value ? ' segmented__option--on' : ''}`}
          onClick={() => onChange(option.value)}
          onKeyDown={(event) => handleKeyDown(event, index)}
        >
          {option.label}
        </button>
      ))}
    </div>
  )
}
