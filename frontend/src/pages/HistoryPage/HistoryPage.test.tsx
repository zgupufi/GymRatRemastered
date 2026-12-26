import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import { correctSession, getSessionDetail, getSessionHistory } from '../../api/sessionHistory'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ToastContext } from '../../components/ui/ToastContext'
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

async function openEditor(unit: WeightUnit = WeightUnit.Kilograms, weightKg = 80) {
  vi.mocked(getSessionDetail).mockResolvedValue({
    ...entry,
    exercises: [
      {
        exerciseId: 'bench',
        exerciseName: 'Bench Press',
        sets: [
          { setNumber: 1, reps: 8, weightKg, repsInReserve: null },
          { setNumber: 2, reps: 8, weightKg, repsInReserve: 2 },
        ],
      },
    ],
  })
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

describe('HistoryPage corrections', () => {
  beforeEach(() => {
    vi.mocked(getSessionHistory).mockResolvedValue({
      items: [entry],
      days: [],
      page: 1,
      pageSize: 5,
      totalCount: 1,
    })
    vi.mocked(correctSession).mockResolvedValue(undefined)
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('saves the weight with a comma as typed', async () => {
    const user = await openEditor()
    const weight = screen.getByRole('textbox', { name: 'Bench Press set 1 weight in kg' })
    await user.clear(weight)
    await user.type(weight, '82,5')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(correctSession).toHaveBeenCalledWith('session', [
      { exerciseId: 'bench', setNumber: 1, reps: 8, weightKg: 82.5, repsInReserve: null },
    ])
  })

  it.each([
    ['an empty weight', '', 'weight in kg'],
    ['a weight above 2000 kg', '2001', 'weight in kg'],
  ])('does not send %s', async (_name, value, field) => {
    const user = await openEditor()
    const weight = screen.getByRole('textbox', { name: `Bench Press set 1 ${field}` })
    await user.clear(weight)
    if (value) await user.type(weight, value)
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(correctSession).not.toHaveBeenCalled()
    expect(await screen.findByText(/Check set 1 of Bench Press/)).toBeInTheDocument()
    expect(weight).toHaveAttribute('aria-invalid', 'true')
    expect(weight).toHaveFocus()
  })

  it('does not send more than 3 reps in reserve', async () => {
    const user = await openEditor()
    const reserve = screen.getByRole('spinbutton', { name: 'Bench Press set 2 reps in reserve' })
    await user.clear(reserve)
    await user.type(reserve, '4')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(correctSession).not.toHaveBeenCalled()
    expect(await screen.findByText(/Check set 2 of Bench Press/)).toBeInTheDocument()
    expect(reserve).toHaveFocus()
  })

  it('does not send zero reps', async () => {
    const user = await openEditor()
    const reps = screen.getByRole('spinbutton', { name: 'Bench Press set 1 reps' })
    await user.clear(reps)
    await user.type(reps, '0')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(correctSession).not.toHaveBeenCalled()
    expect(reps).toHaveFocus()
  })

  it('clears the message once the field is fixed', async () => {
    const user = await openEditor()
    const weight = screen.getByRole('textbox', { name: 'Bench Press set 1 weight in kg' })
    await user.clear(weight)
    await user.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText(/Check set 1 of Bench Press/)).toBeInTheDocument()

    await user.type(weight, '80')

    expect(screen.queryByText(/Check set 1 of Bench Press/)).not.toBeInTheDocument()
    expect(weight).not.toHaveAttribute('aria-invalid')
  })

  it('names the limit in pounds for a pounds user', async () => {
    const user = await openEditor(WeightUnit.Pounds, 82.5)
    const weight = screen.getByRole('textbox', { name: 'Bench Press set 1 weight in lbs' })
    await user.clear(weight)
    await user.type(weight, '4500')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText(/Check set 1 of Bench Press: .* up to \d+(\.\d+)? lbs,/)).toBeInTheDocument()
    expect(correctSession).not.toHaveBeenCalled()
  })

  it('keeps the stored kilograms of a pounds user who changes only the reps', async () => {
    const user = await openEditor(WeightUnit.Pounds, 82.5)
    const reps = screen.getByRole('spinbutton', { name: 'Bench Press set 1 reps' })
    await user.clear(reps)
    await user.type(reps, '9')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(correctSession).toHaveBeenCalledWith('session', [
      { exerciseId: 'bench', setNumber: 1, reps: 9, weightKg: 82.5, repsInReserve: null },
    ])
  })
})
