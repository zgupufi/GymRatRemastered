import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import { ApiError } from '../../api/client'
import { getSessionDetail, getSessionHistory, saveCorrectedSets, type SessionDetail } from '../../api/sessionHistory'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ToastContext } from '../../components/ui/ToastContext'
import { expectNoA11yViolations } from '../../test/a11y'
import { HistoryPage } from './HistoryPage'

vi.mock('../../api/sessionHistory')

const startedAt = new Date().toISOString()
const entry = { id: 'session', workoutName: 'Upper Body A', startedAt, durationSeconds: 3240 }

function authValue(weightUnit: WeightUnit): AuthApi {
  return {
    status: 'authenticated',
    sessionExpired: false,
    user: {
      id: 'user-1',
      firstName: 'Rafael',
      lastName: null,
      email: 'r@example.com',
      weightUnit,
      defaultRestTimeSeconds: 60,
      trainingLevel: null,
    },
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn(),
    updateSettings: vi.fn(),
  }
}

function benchDetail(weightKg = 80): SessionDetail {
  return {
    ...entry,
    exercises: [
      {
        exerciseId: 'bench',
        exerciseName: 'Bench Press',
        sets: [
          { setNumber: 1, reps: 8, weightKg, repsInReserve: null },
          { setNumber: 2, reps: 8, weightKg, repsInReserve: 2 },
          { setNumber: 3, reps: 6, weightKg, repsInReserve: 1 },
        ],
      },
    ],
  }
}

function twoExercises(): SessionDetail {
  return {
    ...entry,
    exercises: [
      benchDetail().exercises[0],
      {
        exerciseId: 'fly',
        exerciseName: 'Cable Fly',
        sets: [{ setNumber: 1, reps: 12, weightKg: 20, repsInReserve: 1 }],
      },
    ],
  }
}

async function openEditor(detail: SessionDetail, unit: WeightUnit = WeightUnit.Kilograms) {
  vi.mocked(getSessionDetail).mockResolvedValue(detail)
  render(
    <AuthContext.Provider value={authValue(unit)}>
      <ToastContext.Provider value={{ showToast: vi.fn() }}>
        <HistoryPage />
      </ToastContext.Provider>
    </AuthContext.Provider>,
  )
  const user = userEvent.setup()
  await user.click(await screen.findByRole('button', { name: /Upper Body A/ }))
  await user.click(await screen.findByRole('button', { name: 'Edit sets' }))
  return user
}

const save = (user: ReturnType<typeof userEvent.setup>) =>
  user.click(screen.getByRole('button', { name: 'Save changes' }))

describe('HistoryPage corrections', () => {
  beforeEach(() => {
    vi.mocked(getSessionHistory).mockResolvedValue({
      items: [entry],
      days: [],
      page: 1,
      pageSize: 5,
      totalCount: 1,
    })
    vi.mocked(saveCorrectedSets).mockResolvedValue(undefined)
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('has no accessibility violations while editing sets', async () => {
    await openEditor(twoExercises())

    await expectNoA11yViolations()
  })

  it('saves the weight with a comma as typed', async () => {
    const user = await openEditor(benchDetail())
    const weight = screen.getByRole('textbox', { name: 'Bench Press set 1 weight in kg' })
    await user.clear(weight)
    await user.type(weight, '82,5')
    await save(user)

    expect(saveCorrectedSets).toHaveBeenCalledWith(
      'session',
      'bench',
      [
        { reps: 8, weightKg: 82.5, repsInReserve: null },
        { reps: 8, weightKg: 80, repsInReserve: 2 },
        { reps: 6, weightKg: 80, repsInReserve: 1 },
      ],
      [
        { reps: 8, weightKg: 80, repsInReserve: null },
        { reps: 8, weightKg: 80, repsInReserve: 2 },
        { reps: 6, weightKg: 80, repsInReserve: 1 },
      ],
    )
  })

  it.each([
    ['an empty weight', ''],
    ['a weight above 2000 kg', '2001'],
  ])('does not send %s', async (_name, value) => {
    const user = await openEditor(benchDetail())
    const weight = screen.getByRole('textbox', { name: 'Bench Press set 1 weight in kg' })
    await user.clear(weight)
    if (value) await user.type(weight, value)
    await save(user)

    expect(saveCorrectedSets).not.toHaveBeenCalled()
    expect(await screen.findByText(/Check set 1 of Bench Press/)).toBeInTheDocument()
    expect(weight).toHaveAttribute('aria-invalid', 'true')
    expect(weight).toHaveFocus()
  })

  it('does not send more than 3 reps in reserve', async () => {
    const user = await openEditor(benchDetail())
    const reserve = screen.getByRole('spinbutton', { name: 'Bench Press set 2 reps in reserve' })
    await user.clear(reserve)
    await user.type(reserve, '4')
    await save(user)

    expect(saveCorrectedSets).not.toHaveBeenCalled()
    expect(await screen.findByText(/Check set 2 of Bench Press/)).toBeInTheDocument()
    expect(reserve).toHaveFocus()
  })

  it('does not send zero reps', async () => {
    const user = await openEditor(benchDetail())
    const reps = screen.getByRole('spinbutton', { name: 'Bench Press set 1 reps' })
    await user.clear(reps)
    await user.type(reps, '0')
    await save(user)

    expect(saveCorrectedSets).not.toHaveBeenCalled()
    expect(reps).toHaveFocus()
  })

  it('clears the message once the field is fixed', async () => {
    const user = await openEditor(benchDetail())
    const weight = screen.getByRole('textbox', { name: 'Bench Press set 1 weight in kg' })
    await user.clear(weight)
    await save(user)
    expect(await screen.findByText(/Check set 1 of Bench Press/)).toBeInTheDocument()

    await user.type(weight, '80')

    expect(screen.queryByText(/Check set 1 of Bench Press/)).not.toBeInTheDocument()
    expect(weight).not.toHaveAttribute('aria-invalid')
  })

  it('names the limit in pounds for a pounds user', async () => {
    const user = await openEditor(benchDetail(82.5), WeightUnit.Pounds)
    const weight = screen.getByRole('textbox', { name: 'Bench Press set 1 weight in lbs' })
    await user.clear(weight)
    await user.type(weight, '4500')
    await save(user)

    expect(await screen.findByText(/Check set 1 of Bench Press: .* up to \d+(\.\d+)? lbs,/)).toBeInTheDocument()
    expect(saveCorrectedSets).not.toHaveBeenCalled()
  })

  it('keeps the stored kilograms of a pounds user whose sets were not touched', async () => {
    const user = await openEditor(benchDetail(82.5), WeightUnit.Pounds)
    const reps = screen.getByRole('spinbutton', { name: 'Bench Press set 1 reps' })
    await user.clear(reps)
    await user.type(reps, '9')
    await save(user)

    expect(saveCorrectedSets).toHaveBeenCalledWith(
      'session',
      'bench',
      [
        { reps: 9, weightKg: 82.5, repsInReserve: null },
        { reps: 8, weightKg: 82.5, repsInReserve: 2 },
        { reps: 6, weightKg: 82.5, repsInReserve: 1 },
      ],
      [
        { reps: 8, weightKg: 82.5, repsInReserve: null },
        { reps: 8, weightKg: 82.5, repsInReserve: 2 },
        { reps: 6, weightKg: 82.5, repsInReserve: 1 },
      ],
    )
  })

  it('removes a set in the middle and closes up the numbers', async () => {
    const user = await openEditor(benchDetail())

    await user.click(screen.getByRole('button', { name: 'Remove set 2 of Bench Press' }))
    expect(screen.getByRole('spinbutton', { name: 'Bench Press set 2 reps' })).toHaveValue(6)
    expect(screen.queryByRole('spinbutton', { name: 'Bench Press set 3 reps' })).not.toBeInTheDocument()
    await save(user)

    expect(saveCorrectedSets).toHaveBeenCalledWith(
      'session',
      'bench',
      [
        { reps: 8, weightKg: 80, repsInReserve: null },
        { reps: 6, weightKg: 80, repsInReserve: 1 },
      ],
      expect.any(Array),
    )
  })

  it('keeps a removed set when the dialog is tapped outside or escaped', async () => {
    const user = await openEditor(benchDetail())

    await user.click(screen.getByRole('button', { name: 'Remove set 2 of Bench Press' }))
    await user.click(screen.getByRole('dialog').parentElement!)
    await user.keyboard('{Escape}')

    expect(screen.getByRole('dialog', { name: 'Edit sets' })).toBeInTheDocument()
    expect(screen.queryByRole('spinbutton', { name: 'Bench Press set 3 reps' })).not.toBeInTheDocument()
  })

  it('keeps an added set when the dialog is tapped outside', async () => {
    const user = await openEditor(benchDetail())

    await user.click(screen.getByRole('button', { name: 'Add set to Bench Press' }))
    await user.click(screen.getByRole('dialog').parentElement!)

    expect(screen.getByRole('dialog', { name: 'Edit sets' })).toBeInTheDocument()
  })

  it('closes on a tap outside when nothing was changed', async () => {
    const user = await openEditor(benchDetail())

    await user.click(screen.getByRole('dialog').parentElement!)

    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Edit sets' })).not.toBeInTheDocument())
  })

  it('closes on a tap outside again after a removed set was added back', async () => {
    const user = await openEditor(benchDetail())
    await user.click(screen.getByRole('button', { name: 'Remove set 3 of Bench Press' }))
    await user.click(screen.getByRole('button', { name: 'Add set to Bench Press' }))
    await user.click(screen.getByRole('dialog').parentElement!)
    expect(screen.getByRole('dialog', { name: 'Edit sets' })).toBeInTheDocument()
  })

  it('adds a set that copies the weight and reps of the last one', async () => {
    const user = await openEditor(benchDetail())

    await user.click(screen.getByRole('button', { name: 'Add set to Bench Press' }))
    expect(screen.getByRole('spinbutton', { name: 'Bench Press set 4 reps' })).toHaveValue(6)
    await save(user)

    expect(saveCorrectedSets).toHaveBeenCalledWith(
      'session',
      'bench',
      [
        { reps: 8, weightKg: 80, repsInReserve: null },
        { reps: 8, weightKg: 80, repsInReserve: 2 },
        { reps: 6, weightKg: 80, repsInReserve: 1 },
        { reps: 6, weightKg: 80, repsInReserve: null },
      ],
      expect.any(Array),
    )
  })

  it('sends only the exercises that changed and keeps the edit open when the second fails', async () => {
    const user = await openEditor(twoExercises())
    vi.mocked(saveCorrectedSets)
      .mockResolvedValueOnce(undefined)
      .mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
    await user.click(screen.getByRole('button', { name: 'Remove set 3 of Bench Press' }))
    await user.click(screen.getByRole('button', { name: 'Add set to Cable Fly' }))
    await save(user)

    expect(saveCorrectedSets).toHaveBeenCalledTimes(2)
    expect(await screen.findByText(/Could not save Cable Fly\. The changes before it were saved/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Save changes' })).toBeInTheDocument()

    await save(user)

    expect(saveCorrectedSets).toHaveBeenCalledTimes(3)
    expect(vi.mocked(saveCorrectedSets).mock.calls[2][1]).toBe('fly')
  })

  it('loads the workout again when the sets were changed on another device', async () => {
    const user = await openEditor(benchDetail())
    vi.mocked(saveCorrectedSets).mockRejectedValue(
      new ApiError(409, 'changed', 'BLException_SessionsService_SetsChanged'),
    )
    const fresh = benchDetail()
    fresh.exercises[0].sets = fresh.exercises[0].sets.slice(0, 2)
    await user.click(screen.getByRole('button', { name: 'Remove set 3 of Bench Press' }))
    vi.mocked(getSessionDetail).mockResolvedValue(fresh)
    await save(user)

    expect(
      await screen.findByText('This workout was changed on another device. Please check the sets.'),
    ).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Edit sets' })).toBeInTheDocument())
    expect(screen.getAllByRole('row')).toHaveLength(3)
  })

  it('says part of the changes may be saved when another device changed the second exercise', async () => {
    const user = await openEditor(twoExercises())
    vi.mocked(saveCorrectedSets)
      .mockResolvedValueOnce(undefined)
      .mockRejectedValueOnce(new ApiError(409, 'changed', 'BLException_SessionsService_SetsChanged'))
    await user.click(screen.getByRole('button', { name: 'Remove set 3 of Bench Press' }))
    await user.click(screen.getByRole('button', { name: 'Add set to Cable Fly' }))
    await save(user)

    expect(
      await screen.findByText(
        'This workout was changed on another device. Some of your changes may already be saved. Please check the sets.',
      ),
    ).toBeInTheDocument()
  })

  it('shows an error when the workout cannot be loaded again after it was changed elsewhere', async () => {
    const user = await openEditor(benchDetail())
    vi.mocked(saveCorrectedSets).mockRejectedValue(
      new ApiError(409, 'changed', 'BLException_SessionsService_SetsChanged'),
    )
    await user.click(screen.getByRole('button', { name: 'Remove set 3 of Bench Press' }))
    vi.mocked(getSessionDetail).mockRejectedValue(new ApiError(0, 'Network request failed'))
    await save(user)

    expect(await screen.findByText(/could not be reloaded/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Save changes' })).toBeInTheDocument()
  })

  it('saves an exercise left with no sets as an empty list', async () => {
    const user = await openEditor(twoExercises())
    for (const n of [3, 2, 1]) {
      await user.click(screen.getByRole('button', { name: `Remove set ${n} of Bench Press` }))
    }
    expect(screen.getByText('No sets left. Add a set to keep this exercise.')).toBeInTheDocument()
    await save(user)

    expect(saveCorrectedSets).toHaveBeenCalledTimes(1)
    expect(vi.mocked(saveCorrectedSets).mock.calls[0][1]).toBe('bench')
    expect(vi.mocked(saveCorrectedSets).mock.calls[0][2]).toEqual([])
  })

  it('disables removing the last set of the whole workout and points to deleting it', async () => {
    const detail = benchDetail()
    detail.exercises[0].sets = detail.exercises[0].sets.slice(0, 1)
    const user = await openEditor(detail)

    expect(screen.getByRole('button', { name: 'Remove set 1 of Bench Press' })).toBeDisabled()
    expect(screen.getByText(/To remove it, delete the session/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Add set to Bench Press' }))
    expect(screen.getByRole('button', { name: 'Remove set 1 of Bench Press' })).toBeEnabled()
  })
})
