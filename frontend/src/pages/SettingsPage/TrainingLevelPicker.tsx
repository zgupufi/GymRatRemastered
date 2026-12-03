import { useId } from 'react'
import type { TrainingLevel } from '../../api/users'
import { TrainingLevelOptions } from '../../components/TrainingLevel/TrainingLevelOptions'
import './TrainingLevelPicker.css'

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
      <TrainingLevelOptions value={value} onChange={onChange} labelledBy={`${id}-label`} describedBy={`${id}-hint`} />
    </div>
  )
}
