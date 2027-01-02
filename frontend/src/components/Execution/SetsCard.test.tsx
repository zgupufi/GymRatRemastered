import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { loadAdjustment } from '../../test/loadAdjustment'
import { emptyDraft, type SetDraft } from './sets'
import { SetsCard } from './SetsCard'

const target: ExerciseTarget = {
  order: 1,
  exerciseId: 'e1',
  sets: 2,
  repsMin: 8,
  repsMax: 12,
  weightKg: 0,
  reps: 8,
  reason: 'AddRep',
  lastWeightKg: 0,
  lastReps: [8],
  setAdjustment: loadAdjustment,
}

function renderCard(shown: ExerciseTarget, first: SetDraft, bodyweight: boolean) {
  render(
    <SetsCard
      drafts={[first, emptyDraft()]}
      previous={undefined}
      target={shown}
      weightStepKg={2.5}
      unit={WeightUnit.Kilograms}
      bodyweight={bodyweight}
      onChange={vi.fn()}
      onToggle={vi.fn()}
      onAdd={vi.fn()}
      onRemove={vi.fn()}
      onAnswerAdvice={vi.fn()}
    />,
  )
}

describe('SetsCard', () => {
  it('shows the weight added to a bodyweight exercise on the next set', () => {
    renderCard(target, { weight: '10', reps: '8', effort: 2, done: true }, true)

    expect(screen.getByRole('textbox', { name: 'Set 2 weight' })).toHaveAttribute('placeholder', '10')
  })

  it('gives no load advice after a hard set of an assisted exercise', () => {
    const assisted = { ...target, weightKg: 40, isAssisted: true, setAdjustment: null }

    renderCard(assisted, { weight: '40', reps: '6', effort: 0, done: true }, false)

    expect(screen.queryByRole('group', { name: 'Load advice' })).not.toBeInTheDocument()
  })
})
