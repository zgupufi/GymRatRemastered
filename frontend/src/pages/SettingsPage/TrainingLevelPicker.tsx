import { useId } from 'react'
import type { TrainingLevel } from '../../api/users'
import './TrainingLevelPicker.css'

const levels: { value: TrainingLevel; description: string }[] = [
  { value: 'Beginner', description: 'New to lifting, or less than about a year of regular training.' },
  { value: 'Intermediate', description: 'About one to three years of regular training.' },
  { value: 'Advanced', description: 'More than three years of regular training.' },
]

interface TrainingLevelPickerProps {
  value: TrainingLevel | null
  onChange: (value: TrainingLevel) => void
}

export function TrainingLevelPicker({ value, onChange }: TrainingLevelPickerProps) {
  const id = useId()

  return (
    <div className="training-level">
      <div className="settings-page__text">
        <span id={`${id}-label`} className="settings-page__key">
          Training level
        </span>
        <span id={`${id}-hint`} className="settings-page__hint">
          {value ? 'Your lifting experience' : 'Your lifting experience. Not chosen yet.'}
        </span>
      </div>
      <div
        className="training-level__options"
        role="radiogroup"
        aria-labelledby={`${id}-label`}
        aria-describedby={`${id}-hint`}
      >
        {levels.map((level) => (
          <label key={level.value} className="training-level__option">
            <input
              type="radio"
              name={`${id}-level`}
              checked={value === level.value}
              onChange={() => onChange(level.value)}
              aria-labelledby={`${id}-${level.value}-name`}
              aria-describedby={`${id}-${level.value}-description`}
            />
            <span className="settings-page__text">
              <strong id={`${id}-${level.value}-name`}>{level.value}</strong>
              <span id={`${id}-${level.value}-description`} className="training-level__description">
                {level.description}
              </span>
            </span>
          </label>
        ))}
      </div>
    </div>
  )
}
