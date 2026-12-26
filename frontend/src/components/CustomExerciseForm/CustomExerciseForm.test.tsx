import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/client'
import {
  ARCHIVED_CUSTOM_EXERCISE_NAME_CODE,
  createCustomExercise,
  getExercise,
  restoreCustomExercise,
  type Exercise,
} from '../../api/exercises'
import { expectNoA11yViolations } from '../../test/a11y'
import { CustomExerciseForm } from './CustomExerciseForm'

vi.mock('../../api/exercises', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../api/exercises')>()),
  createCustomExercise: vi.fn(),
  getExercise: vi.fn(),
  restoreCustomExercise: vi.fn(),
}))

const restored: Exercise = {
  id: 'old',
  name: 'Low cable row',
  mainMuscle: 'Back',
  secondaryMuscles: [],
  equipment: 'Cable',
  difficulty: null,
  movementPattern: null,
  description: null,
  setup: null,
  execution: null,
  youtubeLink: null,
  isCustom: true,
  isArchived: false,
}

async function submitWithName(onSaved = vi.fn()) {
  render(<CustomExerciseForm submitLabel="Create" onClose={vi.fn()} onSaved={onSaved} />)
  await userEvent.type(screen.getByRole('textbox', { name: 'Name' }), 'Low cable row')
  await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Main muscle' }), 'Back')
  await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Equipment' }), 'Cable')
  await userEvent.click(screen.getByRole('button', { name: 'Create' }))
  return onSaved
}

describe('CustomExerciseForm', () => {
  beforeEach(() => {
    vi.resetAllMocks()
    vi.mocked(createCustomExercise).mockRejectedValue(
      new ApiError(400, 'You archived an exercise with this name.', ARCHIVED_CUSTOM_EXERCISE_NAME_CODE, [], 'old'),
    )
  })

  it('offers to restore an archived exercise that has the same name and restores it with its history', async () => {
    vi.mocked(restoreCustomExercise).mockResolvedValue(undefined)
    vi.mocked(getExercise).mockResolvedValue(restored)
    const onSaved = await submitWithName()

    expect(
      await screen.findByText('You archived an exercise with this name. Restore it with its history?'),
    ).toBeInTheDocument()
    await expectNoA11yViolations()
    await userEvent.click(screen.getByRole('button', { name: 'Restore' }))

    expect(restoreCustomExercise).toHaveBeenCalledWith('old')
    await vi.waitFor(() => expect(onSaved).toHaveBeenCalledWith(restored))
  })

  it('shows the error when the restore fails', async () => {
    vi.mocked(restoreCustomExercise).mockRejectedValue(new ApiError(404, 'missing'))
    await submitWithName()

    await userEvent.click(await screen.findByRole('button', { name: 'Restore' }))

    expect(await screen.findByText('We could not find what you were looking for.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Restore' })).not.toBeInTheDocument()
  })

  it('shows the plain message for another failure', async () => {
    vi.mocked(createCustomExercise).mockRejectedValue(
      new ApiError(400, 'You already have a custom exercise with this name.', 'Other'),
    )
    await submitWithName()

    expect(await screen.findByText('You already have a custom exercise with this name.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Restore' })).not.toBeInTheDocument()
  })
})
