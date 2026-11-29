import { Plus } from 'lucide-react'
import { Link } from 'react-router-dom'
import type { Exercise } from '../../api/exercises'
import { musclesLabel } from '../../lib/exerciseLabels'
import { DifficultyChip } from '../ui/DifficultyChip'
import './ExerciseCard.css'

interface ExerciseCardProps {
  exercise: Exercise
  onAdd: (exercise: Exercise) => void
}

export function ExerciseCard({ exercise, onAdd }: ExerciseCardProps) {
  const muscles = [exercise.mainMuscle, musclesLabel(exercise.secondaryMuscles)].filter(Boolean).join(' · ')
  const accessibleName = exercise.isCustom ? `${exercise.name} (custom)` : exercise.name
  return (
    <article className="exercise-card">
      <div className="exercise-card__text">
        <h3 className="exercise-card__name">
          <Link className="exercise-card__link" to={`/exercises/${exercise.id}`} aria-label={accessibleName}>
            {exercise.name}
          </Link>
        </h3>
        <p className="exercise-card__muscles">
          {exercise.isCustom ? `${muscles} · ${exercise.equipment} · Custom` : muscles}
        </p>
        <DifficultyChip difficulty={exercise.difficulty} />
      </div>
      <button
        type="button"
        className="exercise-card__add"
        aria-label={`Add ${accessibleName} to a workout`}
        onClick={() => onAdd(exercise)}
      >
        <Plus size={20} aria-hidden="true" />
      </button>
    </article>
  )
}
