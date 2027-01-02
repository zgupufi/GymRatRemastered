import { useId } from 'react'
import type { TrainingLevel } from '../../api/users'
import './TrainingLevelOptions.css'

const levels: { value: TrainingLevel; description: string }[] = [
  { value: 'Beginner', description: 'New to lifting, or less than about a year of regular training.' },
  { value: 'Intermediate', description: 'About one to three years of regular training.' },
  { value: 'Advanced', description: 'More than three years of regular training.' },
]

interface TrainingLevelOptionsProps {
  value: TrainingLevel | null
  onChange: (value: TrainingLevel) => void
  labelledBy: string
  describedBy: string
}

export function TrainingLevelOptions({ value, onChange, labelledBy, describedBy }: TrainingLevelOptionsProps) {
  const id = useId()

  return (
    <div
      className="training-level-options"
      role="radiogroup"
      aria-labelledby={labelledBy}
      aria-describedby={describedBy}
    >
      {levels.map((level) => (
        <label key={level.value} className="training-level-options__option">
          <input
            type="radio"
            name={`${id}-level`}
            checked={value === level.value}
            onChange={() => onChange(level.value)}
            aria-labelledby={`${id}-${level.value}-name`}
            aria-describedby={`${id}-${level.value}-description`}
          />
          <span className="training-level-options__text">
            <strong id={`${id}-${level.value}-name`}>{level.value}</strong>
            <span id={`${id}-${level.value}-description`} className="training-level-options__description">
              {level.description}
            </span>
          </span>
        </label>
      ))}
    </div>
  )
}
