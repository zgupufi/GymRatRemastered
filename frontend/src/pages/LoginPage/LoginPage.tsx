import { useState, type FormEvent } from 'react'
import { LogIn, Mail } from 'lucide-react'
import { Link, Navigate, useLocation } from 'react-router-dom'
import { friendlyErrorMessage } from '../../api/errors'
import { useAuth } from '../../auth/AuthContext'
import { validateEmail, validateLoginPassword } from '../../auth/validation'
import { AuthBanner, AuthLayout, AuthNotice } from '../../components/auth/AuthLayout'
import { PasswordInput } from '../../components/auth/PasswordInput'
import { Button } from '../../components/ui/Button'
import { Input } from '../../components/ui/Input'

type Field = 'email' | 'password'

export function LoginPage() {
  const { status, login } = useAuth()
  const location = useLocation()
  const routeState = location.state as { notice?: string; from?: string } | null
  const notice = routeState?.notice
  const destination = routeState?.from?.startsWith('/') && !routeState.from.startsWith('//') ? routeState.from : '/'
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [touched, setTouched] = useState<Record<Field, boolean>>({ email: false, password: false })
  const [loading, setLoading] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const supportEmail = (import.meta.env.VITE_SUPPORT_EMAIL as string | undefined)?.trim()

  if (status === 'authenticated') {
    return <Navigate to={destination} replace />
  }

  const errors: Record<Field, string | undefined> = {
    email: touched.email ? validateEmail(email) : undefined,
    password: touched.password ? validateLoginPassword(password) : undefined,
  }

  const touch = (field: Field) => setTouched((current) => ({ ...current, [field]: true }))

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setTouched({ email: true, password: true })
    if (validateEmail(email) || validateLoginPassword(password)) {
      return
    }
    setFailure(null)
    setLoading(true)
    try {
      await login(email.trim(), password)
    } catch (error) {
      setFailure(friendlyErrorMessage(error))
      setLoading(false)
    }
  }

  return (
    <AuthLayout
      accent="emerald"
      title="Welcome back"
      subtitle="Log in to your account to continue your progress."
      footer={
        <>
          Don’t have an account yet?
          <Link to="/register">Sign up</Link>
        </>
      }
    >
      <form className="auth__form" onSubmit={handleSubmit} noValidate>
        {notice && !failure ? <AuthNotice message={notice} /> : null}
        {failure ? <AuthBanner message={failure} /> : null}
        <fieldset className="auth__fields" disabled={loading}>
          <Input
            label="Email"
            type="email"
            name="email"
            id="login-email"
            autoComplete="username"
            placeholder="name@example.com"
            icon={<Mail size={20} />}
            value={email}
            error={errors.email}
            onChange={(event) => setEmail(event.target.value)}
            onBlur={() => touch('email')}
          />
          <PasswordInput
            autoComplete="current-password"
            value={password}
            error={errors.password}
            onChange={(event) => setPassword(event.target.value)}
            onBlur={() => touch('password')}
          />
        </fieldset>
        {supportEmail ? (
          <p className="auth__help">
            Forgot your password? Write to <a href={`mailto:${supportEmail}`}>{supportEmail}</a> and we will send you a
            link.
          </p>
        ) : null}
        <Button type="submit" size="lg" fullWidth loading={loading} className="auth__submit">
          {loading ? null : <LogIn size={20} aria-hidden="true" />}
          {loading ? 'Logging in…' : 'Log in'}
        </Button>
      </form>
    </AuthLayout>
  )
}
