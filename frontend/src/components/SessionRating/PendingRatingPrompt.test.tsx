import { act, cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { getPendingRating, saveJointAches, saveSessionRating, type PendingRating } from '../../api/sessions'
import { ApiError } from '../../api/client'
import { expectNoA11yViolations } from '../../test/a11y'
import { noPendingRating } from '../../test/pendingRating'
import { ToastProvider } from '../ui/Toast'
import { PendingRatingPrompt } from './PendingRatingPrompt'

vi.mock('../../api/sessions')

const due: PendingRating = {
  sessionId: 's1',
  workoutName: 'Push day',
  finishedAt: '2026-11-30T18:40:00Z',
  recordedDurationSeconds: 3852,
  durationNeedsCheck: false,
  isDue: true,
  exercises: [],
}

const overlong: PendingRating = { ...due, recordedDurationSeconds: 33_120, durationNeedsCheck: true }

const title = 'How hard was the whole session?'

function renderPrompt(finishedSessionId?: string) {
  return render(
    <ToastProvider>
      <main>
        <h1>Page heading</h1>
        <PendingRatingPrompt finishedSessionId={finishedSessionId} />
      </main>
    </ToastProvider>,
  )
}

async function settle() {
  await act(async () => {
    await Promise.resolve()
  })
}

let clockOffset = 0
let nowSpy: { mockReturnValue: (value: number) => unknown }

function skipArrivalGuard() {
  clockOffset += 600
}

async function findCard() {
  const heading = await screen.findByRole('heading', { name: title })
  skipArrivalGuard()
  return heading
}

function summary() {
  return screen.getByText(/^Session effort/)
}

function option(name: string) {
  return screen.getByRole('button', { name })
}

describe('PendingRatingPrompt', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  beforeEach(() => {
    const realNow = performance.now.bind(performance)
    nowSpy = vi.spyOn(performance, 'now').mockImplementation(() => realNow() + clockOffset)
    vi.mocked(getPendingRating).mockResolvedValue(due)
    vi.mocked(saveSessionRating).mockResolvedValue()
    vi.mocked(saveJointAches).mockResolvedValue()
  })

  afterEach(() => {
    cleanup()
    localStorage.clear()
    vi.restoreAllMocks()
    vi.resetAllMocks()
  })

  it('asks about the due session without accessibility violations', async () => {
    renderPrompt()

    expect(await screen.findByRole('heading', { name: title })).toBeInTheDocument()
    expect(screen.getByText(/^Push day · /)).toBeInTheDocument()
    expect(screen.getByText('1 h 4 min')).toBeInTheDocument()
    await expectNoA11yViolations()
  })

  it.each([
    ['nothing waits', noPendingRating],
    ['the session is not due yet', { ...due, isDue: false }],
  ])('shows nothing on the dashboard when %s', async (_, pending) => {
    vi.mocked(getPendingRating).mockResolvedValue(pending)
    renderPrompt()
    await settle()

    expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument()
  })

  it('shows nothing when the request fails', async () => {
    vi.mocked(getPendingRating).mockRejectedValue(new Error('offline'))
    renderPrompt()
    await settle()

    expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument()
  })

  it('asks right away about the session that was just finished', async () => {
    vi.mocked(getPendingRating).mockResolvedValue({ ...due, isDue: false })
    renderPrompt('s1')

    expect(await screen.findByText(/Best answered about 30 minutes after training/)).toBeInTheDocument()
  })

  it('does not ask about an older session after a different one was finished', async () => {
    renderPrompt('s2')
    await settle()

    expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument()
  })

  it('saves with one tap, then lets the answer be changed or kept', async () => {
    const user = userEvent.setup()
    renderPrompt()
    await findCard()

    await user.click(option('7 of 10'))

    expect(saveSessionRating).toHaveBeenCalledWith('s1', 7, undefined)
    expect(summary()).toHaveTextContent('Session effort 7 of 10')
    const change = option('Change session effort')
    expect(change).toHaveFocus()
    await expectNoA11yViolations()

    await user.click(change)
    expect(option('7 of 10')).toHaveAttribute('aria-pressed', 'true')
    await user.click(option('Keep'))
    expect(summary()).toHaveTextContent('7 of 10')

    await user.click(option('Change session effort'))
    await user.click(option('10 of 10, maximum'))
    await waitFor(() => expect(saveSessionRating).toHaveBeenLastCalledWith('s1', 10, undefined))
    expect(summary()).toHaveTextContent('10 of 10')
  })

  it('remembers a skip on this device and moves focus to the page heading', async () => {
    const user = userEvent.setup()
    const first = renderPrompt()
    await findCard()

    await user.click(option('Skip'))
    await waitFor(() => expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument())
    expect(screen.getByRole('heading', { name: 'Page heading' })).toHaveFocus()
    expect(saveSessionRating).not.toHaveBeenCalled()

    first.unmount()
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    renderPrompt()
    await settle()
    expect(getPendingRating).toHaveBeenLastCalledWith(['s1'], expect.any(AbortSignal))
  })

  it('ignores unreadable skip storage', async () => {
    localStorage.setItem('gymrat_rating_dismissed', '{broken')
    renderPrompt()

    expect(await screen.findByRole('heading', { name: title })).toBeInTheDocument()
    expect(getPendingRating).toHaveBeenLastCalledWith([], expect.any(AbortSignal))
  })

  it('removes a card nobody touched once it stops waiting', async () => {
    vi.mocked(getPendingRating).mockResolvedValueOnce(due).mockResolvedValue(noPendingRating)
    renderPrompt()
    await findCard()

    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })

    await waitFor(() => expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument())
  })

  it('removes the card when the time to rate has passed', async () => {
    vi.mocked(saveSessionRating).mockRejectedValue(
      new ApiError(400, 'closed', 'BLException_SessionRatingsService_RatingWindowClosed'),
    )
    const user = userEvent.setup()
    renderPrompt()
    await findCard()

    await user.click(option('7 of 10'))

    expect(await screen.findByText('The time to rate this workout has passed.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument())
  })

  it('keeps a corrected duration until the session is rated', async () => {
    const user = userEvent.setup()
    renderPrompt()
    await findCard()

    await user.click(option('Change duration'))
    const input = screen.getByLabelText('Minutes trained')
    expect(input).toHaveValue(64)
    expect(input).toHaveFocus()
    await user.clear(input)
    await user.type(input, '50')
    await user.click(option('Set'))

    expect(saveSessionRating).not.toHaveBeenCalled()
    expect(screen.getByText('50 min')).toBeInTheDocument()
    expect(screen.getByText('Saved when you rate.')).toBeInTheDocument()

    await user.click(option('0 of 10, rest'))
    expect(saveSessionRating).toHaveBeenCalledWith('s1', 0, 50)
  })

  it('saves a duration corrected after the rating', async () => {
    const user = userEvent.setup()
    renderPrompt()
    await findCard()
    await user.click(option('5 of 10, hard'))
    await user.click(option('Change session effort'))

    await user.click(option('Change duration'))
    await user.clear(screen.getByLabelText('Minutes trained'))
    await user.type(screen.getByLabelText('Minutes trained'), '120{Enter}')

    await waitFor(() => expect(saveSessionRating).toHaveBeenLastCalledWith('s1', 5, 120))
    expect(summary()).toHaveTextContent('5 of 10')
  })

  it.each(['', '0', '361'])('rejects "%s" minutes', async (value) => {
    const user = userEvent.setup()
    renderPrompt()
    await findCard()
    await user.click(option('Change duration'))
    const input = screen.getByLabelText('Minutes trained')
    await user.clear(input)
    if (value) {
      await user.type(input, value)
    }

    await user.click(option('Set'))

    expect(screen.getByText('Enter 1 to 360 minutes.')).toHaveAttribute('role', 'alert')
    expect(input).toHaveAttribute('aria-invalid', 'true')
  })

  it('stays open after rating until an overlong timer is corrected', async () => {
    vi.mocked(getPendingRating).mockResolvedValue(overlong)
    const user = userEvent.setup()
    renderPrompt()

    expect(await screen.findByText(/The timer ran for 9 h 12 min/)).toBeInTheDocument()
    skipArrivalGuard()
    expect(screen.getByLabelText('Minutes trained')).toHaveValue(null)
    await expectNoA11yViolations()

    await user.click(option('7 of 10'))
    expect(saveSessionRating).toHaveBeenLastCalledWith('s1', 7, undefined)
    expect(screen.getByRole('heading', { name: title })).toBeInTheDocument()

    await user.type(screen.getByLabelText('Minutes trained'), '60')
    await user.click(option('Set'))

    await waitFor(() => expect(saveSessionRating).toHaveBeenLastCalledWith('s1', 7, 60))
    await user.click(option('Change session effort'))
    expect(screen.getByText('1 h')).toBeInTheDocument()
  })

  it('collapses without a duration when the correction is skipped after rating', async () => {
    vi.mocked(getPendingRating).mockResolvedValue(overlong)
    const user = userEvent.setup()
    renderPrompt()
    await findCard()
    await user.click(option('7 of 10'))

    await user.click(option('Skip'))

    expect(summary()).toHaveTextContent('7 of 10')
    await user.click(option('Change session effort'))
    expect(screen.getByText('not set')).toBeInTheDocument()
  })

  it('goes back to the last saved answer when a save fails', async () => {
    const user = userEvent.setup()
    renderPrompt()
    await findCard()
    await user.click(option('4 of 10'))
    vi.mocked(saveSessionRating).mockRejectedValue(new Error('offline'))
    await user.click(option('Change session effort'))

    await user.click(option('9 of 10'))

    expect(await screen.findByText('Could not save your session rating.')).toBeInTheDocument()
    expect(summary()).toHaveTextContent('4 of 10')
  })

  it('ignores taps for half a second after the card arrives, but not the keyboard', async () => {
    nowSpy.mockReturnValue(1000)
    const user = userEvent.setup()
    renderPrompt()
    await screen.findByRole('heading', { name: title })

    await user.click(option('7 of 10'))
    await user.click(option('Skip'))

    expect(saveSessionRating).not.toHaveBeenCalled()
    expect(screen.getByRole('heading', { name: title })).toBeInTheDocument()

    option('3 of 10').focus()
    await user.keyboard('{Enter}')
    expect(saveSessionRating).toHaveBeenCalledWith('s1', 3, undefined)
  })

  it('accepts taps once the card has settled', async () => {
    const user = userEvent.setup()
    renderPrompt()
    await findCard()

    await user.click(option('7 of 10'))

    expect(saveSessionRating).toHaveBeenCalledWith('s1', 7, undefined)
  })

  it('asks again about a newer session when the app is reopened', async () => {
    vi.mocked(getPendingRating).mockResolvedValueOnce(noPendingRating)
    renderPrompt()
    await settle()

    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })

    expect(await screen.findByRole('heading', { name: title })).toBeInTheDocument()
    expect(getPendingRating).toHaveBeenCalledTimes(2)
  })

  it('keeps the card and the typed minutes when the app is reopened', async () => {
    vi.mocked(getPendingRating).mockResolvedValueOnce(overlong).mockResolvedValue(noPendingRating)
    const user = userEvent.setup()
    renderPrompt()
    await findCard()
    await user.click(option('7 of 10'))
    await user.type(screen.getByLabelText('Minutes trained'), '6')

    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })
    await settle()

    expect(getPendingRating).toHaveBeenCalledTimes(2)
    expect(screen.getByLabelText('Minutes trained')).toHaveValue(6)
  })

  describe('recent session line', () => {
    const recent = {
      sessionId: 's9',
      workoutName: 'Push Day',
      finishedAt: new Date().toISOString(),
      recordedDurationSeconds: 3600,
      durationNeedsCheck: false,
      sessionRpe: 7,
      durationMinutes: null,
      exercises: [
        { exerciseId: 'e1', name: 'Back Squat', hasJointAche: false },
        { exerciseId: 'e2', name: 'Leg Press', hasJointAche: true },
      ],
    }

    beforeEach(() => {
      vi.mocked(getPendingRating).mockResolvedValue({ ...noPendingRating, recent })
    })

    it('shows the saved values in one line', async () => {
      renderPrompt()

      expect(
        await screen.findByText(/Push Day · Today, .* · Effort 7 of 10 · Joint ache: Leg Press/),
      ).toBeInTheDocument()
      expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument()
    })

    it('shows no line without a recent session', async () => {
      vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
      renderPrompt()
      await settle()

      expect(screen.queryByRole('button', { name: 'Change' })).not.toBeInTheDocument()
    })

    it('shows no line on the page of a finished workout', async () => {
      renderPrompt('s9')
      await settle()

      expect(screen.queryByText(/Effort 7 of 10/)).not.toBeInTheDocument()
    })

    it('changes the effort with the saved values as the start', async () => {
      const user = userEvent.setup()
      renderPrompt()
      await user.click(await screen.findByRole('button', { name: 'Change' }))
      expect(screen.getByText(/Session effort/)).toHaveTextContent('7 of 10')
      skipArrivalGuard()

      await user.click(screen.getByRole('button', { name: 'Change session effort' }))
      await user.click(option('4 of 10'))

      expect(saveSessionRating).toHaveBeenCalledWith('s9', 4, undefined)
    })

    it('closes the editor and removes the line when the time to rate has passed', async () => {
      vi.mocked(saveSessionRating).mockRejectedValue(
        new ApiError(400, 'closed', 'BLException_SessionRatingsService_RatingWindowClosed'),
      )
      const user = userEvent.setup()
      renderPrompt()
      await user.click(await screen.findByRole('button', { name: 'Change' }))
      await user.click(screen.getByRole('button', { name: 'Change session effort' }))
      vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)

      await user.click(option('4 of 10'))

      await waitFor(() => expect(screen.queryByText(/Session effort/)).not.toBeInTheDocument())
      expect(screen.queryByRole('button', { name: 'Change' })).not.toBeInTheDocument()
    })

    it('shows nothing of the line after another user signs in', async () => {
      const first = renderPrompt()
      await screen.findByText(/Effort 7 of 10/)
      first.unmount()
      vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)

      renderPrompt()
      await settle()

      expect(screen.queryByText(/Effort 7 of 10/)).not.toBeInTheDocument()
      expect(localStorage.length).toBe(0)
    })

    it('keeps the editor open when a refresh brings a prompt for another session', async () => {
      const user = userEvent.setup()
      renderPrompt()
      await user.click(await screen.findByRole('button', { name: 'Change' }))
      vi.mocked(getPendingRating).mockResolvedValue(due)

      await act(async () => {
        document.dispatchEvent(new Event('visibilitychange'))
        await Promise.resolve()
      })

      expect(screen.getByRole('button', { name: /Leg Press/ })).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Done' })).toBeInTheDocument()
    })

    it('labels the dismiss button of an unrated session Close', async () => {
      vi.mocked(getPendingRating).mockResolvedValue({ ...noPendingRating, recent: { ...recent, sessionRpe: null } })
      const user = userEvent.setup()
      renderPrompt()
      await user.click(await screen.findByRole('button', { name: 'Change' }))

      expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Skip' })).not.toBeInTheDocument()
    })

    it('removes a flag and saves the rest', async () => {
      const user = userEvent.setup()
      renderPrompt()
      await user.click(await screen.findByRole('button', { name: 'Change' }))
      expect(screen.getByRole('button', { name: /Leg Press/ })).toHaveAttribute('aria-pressed', 'true')
      skipArrivalGuard()

      await user.click(screen.getByRole('button', { name: /Leg Press/ }))

      await waitFor(() => expect(saveJointAches).toHaveBeenLastCalledWith('s9', []))
    })
  })

  describe('joint ache note', () => {
    const withExercises: PendingRating = {
      ...due,
      exercises: [
        { exerciseId: 'e1', name: 'Back Squat', hasJointAche: false },
        { exerciseId: 'e2', name: 'Leg Press', hasJointAche: true },
      ],
    }

    it('lists the exercises of the session with the saved answers, without accessibility violations', async () => {
      vi.mocked(getPendingRating).mockResolvedValue(withExercises)
      renderPrompt()
      await findCard()

      expect(screen.getByRole('button', { name: /Back Squat/ })).toHaveAttribute('aria-pressed', 'false')
      expect(screen.getByRole('button', { name: /Leg Press/ })).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByText(/It is not a diagnosis/)).toBeInTheDocument()
      await expectNoA11yViolations()
    })

    it('saves every change with the full list of flagged exercises', async () => {
      vi.mocked(getPendingRating).mockResolvedValue(withExercises)
      const user = userEvent.setup()
      renderPrompt()
      await findCard()

      await user.click(screen.getByRole('button', { name: /Back Squat/ }))
      await waitFor(() => expect(saveJointAches).toHaveBeenLastCalledWith('s1', ['e2', 'e1']))
      await user.click(screen.getByRole('button', { name: /Leg Press/ }))
      await waitFor(() => expect(saveJointAches).toHaveBeenLastCalledWith('s1', ['e1']))
    })

    it('goes back to the saved answer when saving fails', async () => {
      vi.mocked(getPendingRating).mockResolvedValue(withExercises)
      vi.mocked(saveJointAches).mockRejectedValue(new Error('offline'))
      const user = userEvent.setup()
      renderPrompt()
      await findCard()

      await user.click(screen.getByRole('button', { name: /Back Squat/ }))

      await waitFor(() =>
        expect(screen.getByRole('button', { name: /Back Squat/ })).toHaveAttribute('aria-pressed', 'false'),
      )
      expect(await screen.findByText('Could not save your note.')).toBeInTheDocument()
    })

    it('keeps the ache list after the effort rating is skipped and removes it with Done', async () => {
      vi.mocked(getPendingRating).mockResolvedValue(withExercises)
      const user = userEvent.setup()
      renderPrompt()
      await findCard()

      await user.click(option('Skip'))

      await waitFor(() => expect(screen.queryByRole('heading', { name: title })).not.toBeInTheDocument())
      expect(screen.getByText(/Push day/)).toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: /Back Squat/ }))
      await waitFor(() => expect(saveJointAches).toHaveBeenLastCalledWith('s1', ['e2', 'e1']))
      await user.click(option('Done'))
      await waitFor(() => expect(screen.queryByText(/Joint ache or soreness/)).not.toBeInTheDocument())
    })

    it('keeps the ache list while it is used and the next refresh skips the session', async () => {
      vi.mocked(getPendingRating).mockResolvedValueOnce(withExercises).mockResolvedValue(noPendingRating)
      const user = userEvent.setup()
      renderPrompt()
      await findCard()
      await user.click(option('Skip'))

      await act(async () => {
        document.dispatchEvent(new Event('visibilitychange'))
        await Promise.resolve()
      })

      expect(screen.getByText(/Joint ache or soreness/)).toBeInTheDocument()
    })

    it('ignores an early tap on an exercise', async () => {
      nowSpy.mockReturnValue(1000)
      vi.mocked(getPendingRating).mockResolvedValue(withExercises)
      const user = userEvent.setup()
      renderPrompt()
      await screen.findByRole('heading', { name: title })

      await user.click(screen.getByRole('button', { name: /Back Squat/ }))

      expect(saveJointAches).not.toHaveBeenCalled()
    })

    it('is not shown for a session without exercises', async () => {
      renderPrompt()
      await findCard()

      expect(screen.queryByText(/Joint ache or soreness/)).not.toBeInTheDocument()
    })
  })
})
