import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { endDeload, getDeloads, type Deload } from '../../api/deloads'
import { expectNoA11yViolations } from '../../test/a11y'
import { ToastProvider } from '../ui/Toast'
import { DeloadList } from './DeloadList'

vi.mock('../../api/deloads')

const bench: Deload = {
  id: 'd1',
  exerciseId: 'e1',
  exerciseName: 'Bench Press',
  trigger: 'RepeatedDeclines',
  endsAt: '2026-12-09T12:00:00Z',
}

const squat: Deload = { id: 'd2', exerciseId: 'e2', exerciseName: 'Squat', trigger: 'StallAfterRelief', endsAt: null }

function page(items: Deload[]) {
  return { items, page: 1, pageSize: 100, totalCount: items.length }
}

function renderList(onEnded = vi.fn()) {
  render(
    <ToastProvider>
      <DeloadList onEnded={onEnded} />
    </ToastProvider>,
  )
  return onEnded
}

describe('DeloadList', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('lists waiting and running deloads', async () => {
    vi.mocked(getDeloads).mockResolvedValue(page([bench, squat]))
    renderList()

    expect(await screen.findByText(/^Until Wed, Dec 9, \d{1,2}:\d{2}\s[AP]M$/)).toBeInTheDocument()
    expect(screen.getByText('Starts with your next session')).toBeInTheDocument()
    await expectNoA11yViolations()
  })

  it('shows nothing when the deloads cannot be loaded', () => {
    vi.mocked(getDeloads).mockRejectedValue(new Error('offline'))
    renderList()

    expect(screen.queryByRole('heading', { name: 'Deload' })).not.toBeInTheDocument()
  })

  it('asks before ending a deload early', async () => {
    vi.mocked(getDeloads).mockResolvedValue(page([bench, squat]))
    vi.mocked(endDeload).mockResolvedValue(undefined)
    const user = userEvent.setup()
    const onEnded = renderList()

    await user.click(await screen.findByRole('button', { name: 'End deload for Bench Press' }))
    await user.click(screen.getByRole('button', { name: 'Keep deloading' }))
    expect(endDeload).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'End deload for Bench Press' }))
    const dialog = screen.getByRole('dialog', { name: 'End the deload?' })
    expect(within(dialog).getByText('Your next targets for Bench Press go back to normal.')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'End deload' }))

    expect(endDeload).toHaveBeenCalledWith('d1')
    expect(onEnded).toHaveBeenCalledOnce()
    expect(screen.queryByText('Bench Press')).not.toBeInTheDocument()
    expect(screen.getByText('Squat')).toBeInTheDocument()
  })

  it('reloads and explains when ending fails', async () => {
    vi.mocked(getDeloads)
      .mockResolvedValueOnce(page([bench]))
      .mockResolvedValue(page([]))
    vi.mocked(endDeload).mockRejectedValue(new Error('gone'))
    const user = userEvent.setup()
    const onEnded = renderList()

    await user.click(await screen.findByRole('button', { name: 'End deload for Bench Press' }))
    await user.click(screen.getByRole('button', { name: 'End deload' }))

    expect(await screen.findByText('Could not end the deload. Try again.')).toBeInTheDocument()
    expect(onEnded).not.toHaveBeenCalled()
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Deload' })).not.toBeInTheDocument())
  })
})
