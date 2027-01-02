import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { resetPassword } from '../../api/auth'
import { ApiError } from '../../api/client'
import { expectNoA11yViolations } from '../../test/a11y'
import { ResetPasswordPage } from './ResetPasswordPage'

vi.mock('../../api/auth')

function Probe() {
  const location = useLocation()

  return (
    <div>
      <h1>Login page</h1>
      <output>{`${location.pathname}|${(location.state as { notice?: string } | null)?.notice ?? ''}`}</output>
    </div>
  )
}

function renderPage(entry: string) {
  return render(
    <MemoryRouter initialEntries={[entry]}>
      <Routes>
        <Route path="reset-password" element={<ResetPasswordPage />} />
        <Route path="login" element={<Probe />} />
      </Routes>
    </MemoryRouter>,
  )
}

async function fill(password: string, repeat: string) {
  await userEvent.type(screen.getByLabelText('Password'), password)
  await userEvent.type(screen.getByLabelText('Repeat password'), repeat)
  await userEvent.click(screen.getByRole('button', { name: 'Change password' }))
}

describe('ResetPasswordPage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('has no accessibility violations', async () => {
    renderPage('/reset-password#token=abc')

    await expectNoA11yViolations()
  })

  it('explains that the link is missing, without a form', () => {
    renderPage('/reset-password')

    expect(screen.getByRole('alert')).toHaveTextContent('This link is not valid or has expired.')
    expect(screen.queryByLabelText('Password')).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to log in' })).toHaveAttribute('href', '/login')
  })

  it('sends the token from the address, then goes to the login page with a notice', async () => {
    vi.mocked(resetPassword).mockResolvedValue(undefined)
    renderPage('/reset-password#token=abc123')

    await fill('new-password-1', 'new-password-1')

    expect(resetPassword).toHaveBeenCalledWith({ token: 'abc123', newPassword: 'new-password-1' })
    expect(await screen.findByRole('heading', { name: 'Login page' })).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent(
      '/login|Your password was changed. Log in with the new password.',
    )
  })

  it('does not send anything when the two passwords differ or are too short', async () => {
    renderPage('/reset-password#token=abc123')

    await fill('short', 'other')

    expect(screen.getByText('Use at least 8 characters.')).toBeInTheDocument()
    expect(screen.getByText('The two passwords are not the same.')).toBeInTheDocument()
    expect(resetPassword).not.toHaveBeenCalled()
  })

  it('shows one message when the server refuses the link', async () => {
    vi.mocked(resetPassword).mockRejectedValue(
      new ApiError(
        400,
        'The reset link is not valid or has expired. Ask for a new one.',
        'BLException_AuthService_InvalidResetToken',
        [],
      ),
    )
    renderPage('/reset-password#token=abc123')

    await fill('new-password-1', 'new-password-1')

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('This link is not valid or has expired. Ask for a new one.'),
    )
    expect(screen.getByRole('button', { name: 'Change password' })).toBeEnabled()
  })
})
