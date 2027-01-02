import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import { ApiError, setAccessToken } from '../../api/client'
import {
  changePassword,
  deleteAccount,
  downloadExport,
  downloadSetsCsv,
  getUserProfile,
  updateUserSettings,
  type UserProfile,
} from '../../api/users'
import { AuthProvider } from '../../auth/AuthProvider'
import { RequireAuth } from '../../auth/RequireAuth'
import { ToastProvider } from '../../components/ui/Toast'
import { saveBlob } from '../../lib/download'
import { givenRestorableSession } from '../../test/sessionFixture'
import { SettingsPage } from './SettingsPage'
import { expectNoA11yViolations } from '../../test/a11y'

vi.mock('../../api/users')
vi.mock('../../lib/download')

const PROFILE: UserProfile = {
  id: 'u1',
  firstName: 'Rafael',
  lastName: 'Foica',
  email: 'rafael@example.com',
  weightUnit: WeightUnit.Kilograms,
  defaultRestTimeSeconds: 90,
  trainingLevel: null,
}

function LoginProbe() {
  const location = useLocation()
  return <h1 data-from={JSON.stringify(location.state)}>Login page</h1>
}

function renderSettings() {
  givenRestorableSession()
  return render(
    <MemoryRouter initialEntries={['/settings']}>
      <AuthProvider>
        <ToastProvider>
          <Routes>
            <Route element={<RequireAuth />}>
              <Route path="settings" element={<SettingsPage />} />
            </Route>
            <Route path="login" element={<LoginProbe />} />
          </Routes>
        </ToastProvider>
      </AuthProvider>
    </MemoryRouter>,
  )
}

async function openSettings() {
  renderSettings()
  await screen.findByRole('heading', { level: 1, name: 'Settings' })
}

describe('SettingsPage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  beforeEach(() => {
    Object.defineProperty(navigator, 'vibrate', { value: () => true, configurable: true })
    vi.mocked(getUserProfile).mockResolvedValue(PROFILE)
    vi.mocked(updateUserSettings).mockResolvedValue(undefined)
    vi.mocked(changePassword).mockResolvedValue(undefined)
    vi.mocked(deleteAccount).mockResolvedValue(undefined)
  })

  afterEach(() => {
    cleanup()
    Reflect.deleteProperty(navigator, 'vibrate')
    localStorage.clear()
    setAccessToken(null)
    vi.resetAllMocks()
  })

  it('shows the account and the current settings', async () => {
    await openSettings()

    expect(screen.getByText('Rafael Foica')).toBeInTheDocument()
    expect(screen.getByText('rafael@example.com')).toBeInTheDocument()
    expect(screen.getByText('RF')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Kg' })).toBeChecked()
    expect(screen.getByLabelText('Default rest time in seconds')).toHaveTextContent('90')
    for (const name of ['Profile', 'Preferences', 'Data', 'Account', 'Danger zone']) {
      expect(screen.getByRole('heading', { level: 2, name })).toBeInTheDocument()
    }
  })

  it('shows pounds as selected for users who prefer pounds', async () => {
    vi.mocked(getUserProfile).mockResolvedValue({ ...PROFILE, lastName: null, weightUnit: WeightUnit.Pounds })

    await openSettings()

    expect(screen.getByRole('radio', { name: 'Lbs' })).toBeChecked()
    expect(screen.getByText('Rafael')).toBeInTheDocument()
  })

  it('renders nothing when nobody is signed in', () => {
    render(
      <MemoryRouter>
        <AuthProvider>
          <ToastProvider>
            <SettingsPage />
          </ToastProvider>
        </AuthProvider>
      </MemoryRouter>,
    )

    expect(screen.queryByRole('heading', { name: 'Settings' })).not.toBeInTheDocument()
  })

  it('saves the unit at once and the rest time shortly after the last tap', async () => {
    await openSettings()

    await userEvent.click(screen.getByRole('radio', { name: 'Lbs' }))
    await waitFor(() =>
      expect(updateUserSettings).toHaveBeenCalledWith({
        weightUnit: WeightUnit.Pounds,
        defaultRestTimeSeconds: 90,
        trainingLevel: null,
      }),
    )
    await userEvent.click(screen.getByRole('button', { name: 'Increase rest time' }))
    await userEvent.click(screen.getByRole('button', { name: 'Increase rest time' }))
    await userEvent.click(screen.getByRole('button', { name: 'Decrease rest time' }))

    await waitFor(() =>
      expect(updateUserSettings).toHaveBeenLastCalledWith({
        weightUnit: WeightUnit.Pounds,
        defaultRestTimeSeconds: 105,
        trainingLevel: null,
      }),
    )
    expect(updateUserSettings).toHaveBeenCalledTimes(2)
    expect(await screen.findByText('Saved')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument()
  })

  it('selects no training level until one is chosen and says so', async () => {
    await openSettings()

    const group = screen.getByRole('radiogroup', { name: 'Training level' })
    expect(group).toHaveAccessibleDescription('Your lifting experience. Not chosen yet.')
    const levels = within(group).getAllByRole('radio')
    expect(levels).toHaveLength(3)
    for (const level of levels) {
      expect(level).not.toBeChecked()
    }
  })

  it('describes each training level in plain words', async () => {
    await openSettings()

    expect(screen.getByRole('radio', { name: 'Beginner' })).toHaveAccessibleDescription(
      'New to lifting, or less than about a year of regular training.',
    )
    expect(screen.getByRole('radio', { name: 'Intermediate' })).toHaveAccessibleDescription(
      'About one to three years of regular training.',
    )
    expect(screen.getByRole('radio', { name: 'Advanced' })).toHaveAccessibleDescription(
      'More than three years of regular training.',
    )
  })

  it('shows the saved training level as selected', async () => {
    vi.mocked(getUserProfile).mockResolvedValue({ ...PROFILE, trainingLevel: 'Advanced' })

    await openSettings()

    expect(screen.getByRole('radio', { name: 'Advanced' })).toBeChecked()
    expect(screen.getByRole('radiogroup', { name: 'Training level' })).toHaveAccessibleDescription(
      'Your lifting experience',
    )
  })

  it('stores the chosen training level at once', async () => {
    await openSettings()

    await userEvent.click(screen.getByRole('radio', { name: 'Beginner' }))

    expect(screen.getByRole('radio', { name: 'Beginner' })).toBeChecked()
    await waitFor(() =>
      expect(updateUserSettings).toHaveBeenCalledWith({
        weightUnit: WeightUnit.Kilograms,
        defaultRestTimeSeconds: 90,
        trainingLevel: 'Beginner',
      }),
    )
  })

  it('has vibration on by default and stores the choice on the phone at once', async () => {
    await openSettings()
    const vibration = screen.getByRole('switch', { name: 'Vibration' })
    expect(vibration).toBeChecked()

    await userEvent.click(vibration)

    expect(vibration).not.toBeChecked()
    expect(localStorage.getItem('gymrat.haptics')).toBe('off')
    expect(updateUserSettings).not.toHaveBeenCalled()
  })

  it('hides vibration where the browser cannot vibrate', async () => {
    Reflect.deleteProperty(navigator, 'vibrate')

    await openSettings()

    expect(screen.queryByText('Vibration')).not.toBeInTheDocument()
    expect(screen.getByRole('switch', { name: 'Rest on lock screen' })).toBeInTheDocument()
  })

  it('shows vibration as off when it was turned off on this device', async () => {
    localStorage.setItem('gymrat.haptics', 'off')

    await openSettings()

    expect(screen.getByRole('switch', { name: 'Vibration' })).not.toBeChecked()
  })

  it('keeps the vibration choice on the phone when the server cannot be reached', async () => {
    vi.mocked(updateUserSettings).mockRejectedValue(new ApiError(500, 'Boom'))
    await openSettings()

    await userEvent.click(screen.getByRole('switch', { name: 'Vibration' }))

    expect(localStorage.getItem('gymrat.haptics')).toBe('off')
  })

  it('has the lock screen rest timer off by default and stores it at once', async () => {
    await openSettings()
    const lockScreen = screen.getByRole('switch', { name: 'Rest on lock screen' })
    expect(lockScreen).not.toBeChecked()

    await userEvent.click(lockScreen)

    expect(localStorage.getItem('gymrat.restNowPlaying')).toBe('on')
    expect(updateUserSettings).not.toHaveBeenCalled()
  })

  it('shows the lock screen rest timer as on when it was turned on on this device', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')

    await openSettings()

    expect(screen.getByRole('switch', { name: 'Rest on lock screen' })).toBeChecked()
  })

  it('saves kilograms when kilograms is selected', async () => {
    vi.mocked(getUserProfile).mockResolvedValue({ ...PROFILE, weightUnit: WeightUnit.Pounds })
    await openSettings()

    await userEvent.click(screen.getByRole('radio', { name: 'Kg' }))

    await waitFor(() =>
      expect(updateUserSettings).toHaveBeenCalledWith({
        weightUnit: WeightUnit.Kilograms,
        defaultRestTimeSeconds: 90,
        trainingLevel: null,
      }),
    )
  })

  it('stops the rest time at the minimum', async () => {
    vi.mocked(getUserProfile).mockResolvedValue({ ...PROFILE, defaultRestTimeSeconds: 30 })
    await openSettings()

    expect(screen.getByRole('button', { name: 'Decrease rest time' })).toBeDisabled()
  })

  it('caps the rest time at the maximum', async () => {
    vi.mocked(getUserProfile).mockResolvedValue({ ...PROFILE, defaultRestTimeSeconds: 595 })
    await openSettings()

    await userEvent.click(screen.getByRole('button', { name: 'Increase rest time' }))

    expect(screen.getByLabelText('Default rest time in seconds')).toHaveTextContent('600')
    expect(screen.getByRole('button', { name: 'Increase rest time' })).toBeDisabled()
  })

  it('goes back to the stored choice and says so when saving fails', async () => {
    vi.mocked(updateUserSettings).mockRejectedValue(new ApiError(500, 'Boom'))
    await openSettings()

    await userEvent.click(screen.getByRole('radio', { name: 'Lbs' }))

    expect(await screen.findByText(/Could not save the weight unit/)).toBeInTheDocument()
    expect(await screen.findByText(/went wrong|try again|Boom/i)).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Kg' })).toBeChecked()
  })

  it('saves a waiting rest time when the tab is hidden', async () => {
    renderSettings()
    await screen.findByRole('heading', { level: 1, name: 'Settings' })

    await userEvent.click(screen.getByRole('button', { name: 'Increase rest time' }))
    window.dispatchEvent(new Event('pagehide'))

    await waitFor(() =>
      expect(updateUserSettings).toHaveBeenCalledWith({
        weightUnit: WeightUnit.Kilograms,
        defaultRestTimeSeconds: 105,
        trainingLevel: null,
      }),
    )
  })

  it('ends with the second choice when two are made quickly', async () => {
    let finish: () => void = () => undefined
    vi.mocked(updateUserSettings).mockReturnValueOnce(new Promise<void>((resolve) => (finish = resolve)))
    vi.mocked(updateUserSettings).mockResolvedValue(undefined)
    await openSettings()

    await userEvent.click(screen.getByRole('radio', { name: 'Lbs' }))
    await userEvent.click(screen.getByRole('radio', { name: 'Advanced' }))
    expect(updateUserSettings).toHaveBeenCalledTimes(1)
    finish()

    await waitFor(() => expect(updateUserSettings).toHaveBeenCalledTimes(2))
    expect(updateUserSettings).toHaveBeenLastCalledWith({
      weightUnit: WeightUnit.Pounds,
      defaultRestTimeSeconds: 90,
      trainingLevel: 'Advanced',
    })
  })

  it('saves a rest time that is still waiting when the page is left', async () => {
    const view = renderSettings()
    await screen.findByRole('heading', { level: 1, name: 'Settings' })

    await userEvent.click(screen.getByRole('button', { name: 'Increase rest time' }))
    view.unmount()

    await waitFor(() =>
      expect(updateUserSettings).toHaveBeenCalledWith({
        weightUnit: WeightUnit.Kilograms,
        defaultRestTimeSeconds: 105,
        trainingLevel: null,
      }),
    )
  })

  it('downloads the JSON export', async () => {
    const blob = new Blob(['{}'])
    vi.mocked(downloadExport).mockResolvedValue(blob)
    await openSettings()

    await userEvent.click(screen.getByRole('button', { name: 'Download JSON' }))

    await waitFor(() => expect(saveBlob).toHaveBeenCalledWith(blob, 'gymrat-export.json'))
  })

  it('downloads the sets as CSV', async () => {
    const blob = new Blob(['a,b'])
    vi.mocked(downloadSetsCsv).mockResolvedValue(blob)
    await openSettings()

    await userEvent.click(screen.getByRole('button', { name: 'Download CSV' }))

    await waitFor(() => expect(saveBlob).toHaveBeenCalledWith(blob, 'gymrat-sets.csv'))
  })

  it('shows an error when a download fails', async () => {
    vi.mocked(downloadExport).mockRejectedValue(new ApiError(500, 'Boom'))
    await openSettings()

    await userEvent.click(screen.getByRole('button', { name: 'Download JSON' }))

    expect(await screen.findByText(/went wrong|try again|issue/i)).toBeInTheDocument()
    expect(saveBlob).not.toHaveBeenCalled()
    expect(screen.getByRole('button', { name: 'Download JSON' })).toBeEnabled()
  })

  it('logs out and sends the user to the login page', async () => {
    await openSettings()

    await userEvent.click(screen.getByRole('button', { name: 'Log out' }))

    await waitFor(() => expect(localStorage.length).toBe(0))
  })

  describe('change password', () => {
    async function openForm() {
      await openSettings()
      await userEvent.click(screen.getByRole('button', { name: 'Change password' }))
    }

    it('keeps the form hidden until it is opened and can be cancelled', async () => {
      await openSettings()
      expect(screen.queryByLabelText('Current password')).not.toBeInTheDocument()

      await userEvent.click(screen.getByRole('button', { name: 'Change password' }))
      expect(screen.getByLabelText('Current password')).toBeInTheDocument()

      await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))
      expect(screen.queryByLabelText('Current password')).not.toBeInTheDocument()
    })

    it('validates every field before sending anything', async () => {
      await openForm()

      await userEvent.click(screen.getByRole('button', { name: 'Update password' }))

      expect(screen.getByText('Enter your password.')).toBeInTheDocument()
      expect(screen.getByText('Choose a password.')).toBeInTheDocument()
      expect(changePassword).not.toHaveBeenCalled()
    })

    it('rejects a confirmation that does not match', async () => {
      await openForm()
      await userEvent.type(screen.getByLabelText('Current password'), 'old-password')
      await userEvent.type(screen.getByLabelText('New password'), 'new-password-1')
      await userEvent.type(screen.getByLabelText('Confirm new password'), 'new-password-2')

      await userEvent.click(screen.getByRole('button', { name: 'Update password' }))

      expect(screen.getByText('The passwords do not match.')).toBeInTheDocument()
      expect(changePassword).not.toHaveBeenCalled()
    })

    it('changes the password and sends the user to log in again', async () => {
      await openForm()
      await userEvent.type(screen.getByLabelText('Current password'), 'old-password')
      await userEvent.type(screen.getByLabelText('New password'), 'new-password-1')
      await userEvent.type(screen.getByLabelText('Confirm new password'), 'new-password-1')

      await userEvent.click(screen.getByRole('button', { name: 'Update password' }))

      await waitFor(() => expect(changePassword).toHaveBeenCalledWith('old-password', 'new-password-1'))
      expect(await screen.findByRole('heading', { level: 1, name: 'Login page' })).toBeInTheDocument()
      expect(await screen.findByText('Password changed. Log in again with the new one.')).toBeInTheDocument()
    })

    it('blames the new password and sends nothing when it equals the current one', async () => {
      await openForm()
      await userEvent.type(screen.getByLabelText('Current password'), 'same-password-1')
      await userEvent.type(screen.getByLabelText('New password'), 'same-password-1')
      await userEvent.type(screen.getByLabelText('Confirm new password'), 'same-password-1')

      await userEvent.click(screen.getByRole('button', { name: 'Update password' }))

      expect(screen.getByText('Choose a password that differs from the current one.')).toBeInTheDocument()
      expect(changePassword).not.toHaveBeenCalled()
    })

    it('shows a connection error above the buttons and not under a field', async () => {
      vi.mocked(changePassword).mockRejectedValue(new TypeError('Failed to fetch'))
      await openForm()
      await userEvent.type(screen.getByLabelText('Current password'), 'old-password')
      await userEvent.type(screen.getByLabelText('New password'), 'new-password-1')
      await userEvent.type(screen.getByLabelText('Confirm new password'), 'new-password-1')

      await userEvent.click(screen.getByRole('button', { name: 'Update password' }))

      await waitFor(() => expect(document.querySelector('.settings-page__form-error')).toHaveTextContent(/./))
      expect(document.querySelector('.settings-page__form-error')).toHaveAttribute('role', 'alert')
      expect(screen.getByLabelText('Current password')).not.toHaveAttribute('aria-invalid', 'true')
    })

    it('shows the server error when the current password is wrong', async () => {
      vi.mocked(changePassword).mockRejectedValue(
        new ApiError(400, 'The password is not correct.', 'BLException_UsersService_InvalidPassword'),
      )
      await openForm()
      await userEvent.type(screen.getByLabelText('Current password'), 'wrong-password')
      await userEvent.type(screen.getByLabelText('New password'), 'new-password-1')
      await userEvent.type(screen.getByLabelText('Confirm new password'), 'new-password-1')

      await userEvent.click(screen.getByRole('button', { name: 'Update password' }))

      expect(await screen.findByText('The password is not correct.')).toBeInTheDocument()
      expect(screen.getByRole('heading', { level: 1, name: 'Settings' })).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Update password' })).toBeEnabled()
    })
  })

  describe('delete account', () => {
    async function openDialog() {
      await openSettings()
      await userEvent.click(screen.getByRole('button', { name: 'Delete account' }))
      return screen.findByRole('dialog', { name: 'Delete your account?' })
    }

    it('lists what is deleted and can be cancelled', async () => {
      const dialog = await openDialog()

      expect(within(dialog).getByText('Every session and logged set')).toBeInTheDocument()

      await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))

      await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      expect(deleteAccount).not.toHaveBeenCalled()
    })

    it('cannot be cancelled while the deletion is running', async () => {
      vi.mocked(deleteAccount).mockReturnValue(new Promise(() => undefined))
      const dialog = await openDialog()
      await userEvent.type(within(dialog).getByLabelText('Enter your current password to confirm'), 'my-password')
      await userEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))
      await waitFor(() => expect(deleteAccount).toHaveBeenCalled())

      expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled()
      await userEvent.keyboard('{Escape}')
      await userEvent.click(within(dialog).getByRole('button', { name: 'Close' }))

      expect(screen.getByRole('dialog', { name: 'Delete your account?' })).toBeInTheDocument()
      expect(within(dialog).getByText('Deleting your account…')).toBeInTheDocument()
    })

    it('tells the user when a deletion fails after the dialog was closed', async () => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
      try {
        let fail: (error: Error) => void = () => undefined
        vi.mocked(deleteAccount).mockReturnValue(new Promise((_, reject) => (fail = reject)))
        const dialog = await openDialog()
        await userEvent.type(within(dialog).getByLabelText('Enter your current password to confirm'), 'my-password')
        await userEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))
        await waitFor(() => expect(deleteAccount).toHaveBeenCalled())
        await act(async () => {
          await vi.advanceTimersByTimeAsync(31_000)
        })
        await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

        await act(async () => fail(new Error('boom')))

        expect(await screen.findByText('Your account could not be deleted. Try again.')).toBeInTheDocument()
        await userEvent.click(screen.getByRole('button', { name: 'Delete account' }))
        const reopened = await screen.findByRole('dialog', { name: 'Delete your account?' })
        expect(within(reopened).getByLabelText('Enter your current password to confirm')).toHaveValue('')
        expect(within(reopened).queryByText(/Check your connection|not correct/)).not.toBeInTheDocument()
      } finally {
        vi.useRealTimers()
      }
    })

    it('lets the user close the dialog when the deletion hangs', async () => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
      try {
        vi.mocked(deleteAccount).mockReturnValue(new Promise(() => undefined))
        const dialog = await openDialog()
        await userEvent.type(within(dialog).getByLabelText('Enter your current password to confirm'), 'my-password')
        await userEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))
        await waitFor(() => expect(deleteAccount).toHaveBeenCalled())

        await act(async () => {
          await vi.advanceTimersByTimeAsync(31_000)
        })
        expect(within(dialog).getByText(/taking longer than expected/)).toBeInTheDocument()
        await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))

        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      } finally {
        vi.useRealTimers()
      }
    })

    it('asks for the password before deleting', async () => {
      const dialog = await openDialog()

      await userEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))

      expect(within(dialog).getByText('Enter your password.')).toBeInTheDocument()
      expect(deleteAccount).not.toHaveBeenCalled()
    })

    it('deletes the account with the password and sends the user to the login page', async () => {
      const dialog = await openDialog()
      await userEvent.type(within(dialog).getByLabelText('Enter your current password to confirm'), 'my-password')

      await userEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))

      await waitFor(() => expect(deleteAccount).toHaveBeenCalledWith('my-password'))
      expect(await screen.findByRole('heading', { level: 1, name: 'Login page' })).toBeInTheDocument()
      expect(await screen.findByText('Your account was deleted.')).toBeInTheDocument()
      await waitFor(() =>
        expect(screen.getByRole('heading', { level: 1, name: 'Login page' })).toHaveAttribute('data-from', '{}'),
      )
    })

    it('keeps the dialog open and shows the error when the password is wrong', async () => {
      vi.mocked(deleteAccount).mockRejectedValue(
        new ApiError(400, 'The password is not correct.', 'BLException_UsersService_InvalidPassword'),
      )
      const dialog = await openDialog()
      await userEvent.type(within(dialog).getByLabelText('Enter your current password to confirm'), 'wrong')

      await userEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))

      expect(await within(dialog).findByText('The password is not correct.')).toBeInTheDocument()
      expect(within(dialog).getByRole('button', { name: 'Delete account' })).toBeEnabled()
    })

    it('clears the typed password and error after closing', async () => {
      const dialog = await openDialog()
      await userEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))
      await userEvent.type(within(dialog).getByLabelText('Enter your current password to confirm'), 'abc')
      await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
      await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

      const reopened = await (async () => {
        await userEvent.click(screen.getByRole('button', { name: 'Delete account' }))
        return screen.findByRole('dialog', { name: 'Delete your account?' })
      })()

      expect(within(reopened).getByLabelText('Enter your current password to confirm')).toHaveValue('')
      expect(within(reopened).queryByText('Enter your password.')).not.toBeInTheDocument()
    })
  })

  it('has no accessibility violations', async () => {
    await openSettings()

    await expectNoA11yViolations()
  })
})
