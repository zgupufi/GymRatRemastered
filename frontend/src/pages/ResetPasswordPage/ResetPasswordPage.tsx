import { useEffect, useState, type FormEvent } from 'react'
import { KeyRound, Lock } from 'lucide-react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { resetPassword } from '../../api/auth'
import { ApiError } from '../../api/client'
import { friendlyErrorMessage } from '../../api/errors'
import { MAXIMUM_PASSWORD_LENGTH, MINIMUM_PASSWORD_LENGTH, validateNewPassword } from '../../auth/validation'
import { AuthBanner, AuthLayout } from '../../components/auth/AuthLayout'
import { PasswordInput } from '../../components/auth/PasswordInput'
import { Button } from '../../components/ui/Button'
import { Input } from '../../components/ui/Input'

const PASSWORD_CHANGED = 'Your password was changed. Log in with the new password.'
const INVALID_LINK = 'This link is not valid or has expired. Ask for a new one.'
const MISMATCH = 'The two passwords are not the same.'

function readToken(hash: string): string {
  return new URLSearchParams(hash.replace(/^#/, '')).get('token') ?? ''
}

export function ResetPasswordPage() {
  const location = useLocation()
  const navigate = useNavigate()
  const [token] = useState(() => readToken(location.hash))
  const [password, setPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [touched, setTouched] = useState({ password: false, repeat: false })
  const [loading, setLoading] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  useEffect(() => {
    if (location.hash) {
      void navigate(location.pathname, { replace: true })
    }
  }, [location.hash, location.pathname, navigate])

  const checks = {
    password: validateNewPassword(password),
    repeat: repeat === password ? undefined : MISMATCH,
  }
  const errors = {
    password: touched.password ? checks.password : undefined,
    repeat: touched.repeat ? checks.repeat : undefined,
  }

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setTouched({ password: true, repeat: true })
    if (checks.password || checks.repeat) {
      return
    }
    setFailure(null)
    setLoading(true)
    try {
      await resetPassword({ token, newPassword: password })
      void navigate('/login', { replace: true, state: { notice: PASSWORD_CHANGED } })
    } catch (error) {
      setFailure(
        error instanceof ApiError && error.status === 400 && error.code ? INVALID_LINK : friendlyErrorMessage(error),
      )
      setLoading(false)
    }
  }

  if (!token) {
    return (
      <AuthLayout
        accent="emerald"
        title="Link not valid"
        subtitle="This page needs the link you were sent."
        footer={<Link to="/login">Back to log in</Link>}
      >
        <AuthBanner message={INVALID_LINK} />
      </AuthLayout>
    )
  }

  return (
    <AuthLayout
      accent="emerald"
      title="Choose a new password"
      subtitle="You will log in with it on every device."
      footer={<Link to="/login">Back to log in</Link>}
    >
      <form className="auth__form" onSubmit={handleSubmit} noValidate>
        {failure ? <AuthBanner message={failure} /> : null}
        <fieldset className="auth__fields" disabled={loading}>
          <PasswordInput
            autoComplete="new-password"
            hint={`Use ${MINIMUM_PASSWORD_LENGTH} to ${MAXIMUM_PASSWORD_LENGTH} characters.`}
            value={password}
            error={errors.password}
            onChange={(event) => setPassword(event.target.value)}
            onBlur={() => setTouched((current) => ({ ...current, password: true }))}
          />
          <Input
            label="Repeat password"
            type="password"
            name="repeatPassword"
            id="reset-repeat"
            autoComplete="new-password"
            placeholder="••••••••"
            icon={<Lock size={20} />}
            value={repeat}
            error={errors.repeat}
            onChange={(event) => setRepeat(event.target.value)}
            onBlur={() => setTouched((current) => ({ ...current, repeat: true }))}
          />
        </fieldset>
        <Button type="submit" size="lg" fullWidth loading={loading} className="auth__submit">
          {loading ? null : <KeyRound size={20} aria-hidden="true" />}
          {loading ? 'Saving…' : 'Change password'}
        </Button>
      </form>
    </AuthLayout>
  )
}
