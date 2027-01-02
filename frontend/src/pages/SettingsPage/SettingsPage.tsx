import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { ChevronRight, Minus, Plus } from 'lucide-react'
import { useNavigate } from 'react-router-dom'
import { WeightUnit } from '../../api/auth'
import { ApiError } from '../../api/client'
import { friendlyErrorMessage } from '../../api/errors'
import { changePassword, deleteAccount, downloadExport, downloadSetsCsv, type UserProfile } from '../../api/users'
import { useAuth } from '../../auth/AuthContext'
import { validateLoginPassword, validateNewPassword } from '../../auth/validation'
import { BackButton } from '../../components/ui/BackButton'
import { Button } from '../../components/ui/Button'
import { Input } from '../../components/ui/Input'
import { Modal } from '../../components/ui/Modal'
import { SegmentedControl } from '../../components/ui/SegmentedControl'
import { Switch } from '../../components/ui/Switch'
import { useToast } from '../../components/ui/ToastContext'
import { saveBlob } from '../../lib/download'
import { canVibrate, readHapticsEnabled, writeHapticsEnabled } from '../../lib/haptics'
import { readNowPlayingEnabled, writeNowPlayingEnabled } from '../../lib/restNowPlaying'
import { TrainingLevelPicker } from './TrainingLevelPicker'
import './SettingsPage.css'

export const MIN_REST_SECONDS = 30
export const MAX_REST_SECONDS = 600
export const REST_STEP_SECONDS = 15

type UnitKey = 'kg' | 'lbs'

const unitOptions: { value: UnitKey; label: string }[] = [
  { value: 'kg', label: 'Kg' },
  { value: 'lbs', label: 'Lbs' },
]

function fullNameOf(user: UserProfile): string {
  return [user.firstName, user.lastName].filter(Boolean).join(' ')
}

function initialsOf(user: UserProfile): string {
  return [user.firstName, user.lastName]
    .filter(Boolean)
    .map((name) => (name as string).slice(0, 1).toUpperCase())
    .join('')
}

function ProfileSection({ user }: { user: UserProfile }) {
  return (
    <section className="settings-page__section" aria-labelledby="settings-profile">
      <h2 id="settings-profile">Profile</h2>
      <div className="settings-page__group">
        <div className="settings-page__row settings-page__row--profile">
          <span className="settings-page__avatar" aria-hidden="true">
            {initialsOf(user)}
          </span>
          <div className="settings-page__text">
            <strong>{fullNameOf(user)}</strong>
            <span className="settings-page__hint">{user.email}</span>
          </div>
        </div>
      </div>
    </section>
  )
}

interface Stored {
  unit: UnitKey
  restSeconds: number
  trainingLevel: UserProfile['trainingLevel']
}

function sameStored(a: Stored, b: Stored): boolean {
  return a.unit === b.unit && a.restSeconds === b.restSeconds && a.trainingLevel === b.trainingLevel
}

const REST_SAVE_DELAY_MS = 600

const STATUS_TEXT = {
  idle: '',
  saving: 'Saving…',
  saved: 'Saved',
  error: 'Could not save. Your last change was undone.',
}

function PreferencesSection({ user }: { user: UserProfile }) {
  const { updateSettings } = useAuth()
  const { showToast } = useToast()
  const [unit, setUnit] = useState<UnitKey>(user.weightUnit === WeightUnit.Pounds ? 'lbs' : 'kg')
  const [restSeconds, setRestSeconds] = useState(user.defaultRestTimeSeconds)
  const [haptics, setHaptics] = useState(readHapticsEnabled)
  const [lockScreen, setLockScreen] = useState(readNowPlayingEnabled)
  const [trainingLevel, setTrainingLevel] = useState(user.trainingLevel)
  const [status, setStatus] = useState<'idle' | 'saving' | 'saved' | 'error'>('idle')
  const latest = useRef<Stored>({ unit, restSeconds, trainingLevel })
  const stored = useRef<Stored>({ unit, restSeconds, trainingLevel })
  const timer = useRef<number | undefined>(undefined)
  const queue = useRef<Promise<void>>(Promise.resolve())
  const pending = useRef(0)
  const failed = useRef(false)

  const flush = useCallback(() => {
    window.clearTimeout(timer.current)
    timer.current = undefined
    pending.current += 1
    setStatus('saving')
    queue.current = queue.current.then(async () => {
      const payload = { ...latest.current }
      try {
        if (!sameStored(payload, stored.current)) {
          await updateSettings({
            weightUnit: payload.unit === 'lbs' ? WeightUnit.Pounds : WeightUnit.Kilograms,
            defaultRestTimeSeconds: payload.restSeconds,
            trainingLevel: payload.trainingLevel,
          })
          stored.current = payload
        }
        failed.current = false
      } catch (error) {
        failed.current = true
        const previous = stored.current
        const reverted: string[] = []
        if (latest.current.unit === payload.unit && payload.unit !== previous.unit) {
          latest.current.unit = previous.unit
          setUnit(previous.unit)
          reverted.push('the weight unit')
        }
        if (latest.current.restSeconds === payload.restSeconds && payload.restSeconds !== previous.restSeconds) {
          latest.current.restSeconds = previous.restSeconds
          setRestSeconds(previous.restSeconds)
          reverted.push('the rest time')
        }
        if (
          latest.current.trainingLevel === payload.trainingLevel &&
          payload.trainingLevel !== previous.trainingLevel
        ) {
          latest.current.trainingLevel = previous.trainingLevel
          setTrainingLevel(previous.trainingLevel)
          reverted.push('the training level')
        }
        const what = reverted.length > 0 ? `${reverted.join(' and ')}, so it went back` : 'your settings'
        showToast('error', `Could not save ${what}. ${friendlyErrorMessage(error)}`)
      } finally {
        pending.current -= 1
        if (pending.current === 0) {
          setStatus(failed.current ? 'error' : 'saved')
        }
      }
    })
  }, [updateSettings, showToast])

  const flushRef = useRef(flush)
  useEffect(() => {
    flushRef.current = flush
  }, [flush])

  useEffect(() => {
    const flushWaiting = () => {
      if (timer.current !== undefined) {
        flushRef.current()
      }
    }
    const onHidden = () => {
      if (document.visibilityState === 'hidden') {
        flushWaiting()
      }
    }
    document.addEventListener('visibilitychange', onHidden)
    window.addEventListener('pagehide', flushWaiting)
    return () => {
      document.removeEventListener('visibilitychange', onHidden)
      window.removeEventListener('pagehide', flushWaiting)
      flushWaiting()
    }
  }, [])

  const changeUnit = (value: UnitKey) => {
    setUnit(value)
    latest.current.unit = value
    flush()
  }

  const changeLevel = (value: UserProfile['trainingLevel']) => {
    setTrainingLevel(value)
    latest.current.trainingLevel = value
    flush()
  }

  const changeRest = (delta: number) => {
    const next = Math.min(MAX_REST_SECONDS, Math.max(MIN_REST_SECONDS, latest.current.restSeconds + delta))
    latest.current.restSeconds = next
    setRestSeconds(next)
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(flush, REST_SAVE_DELAY_MS)
  }

  const changeHaptics = (value: boolean) => {
    setHaptics(value)
    writeHapticsEnabled(value)
  }

  const changeLockScreen = (value: boolean) => {
    setLockScreen(value)
    writeNowPlayingEnabled(value)
  }

  return (
    <section className="settings-page__section" aria-labelledby="settings-preferences">
      <h2 id="settings-preferences">Preferences</h2>
      <div className="settings-page__group">
        <div className="settings-page__row">
          <span className="settings-page__key">Weight unit</span>
          <div>
            <SegmentedControl label="Weight unit" options={unitOptions} value={unit} onChange={changeUnit} />
          </div>
        </div>
        <div className="settings-page__row">
          <div className="settings-page__text">
            <span className="settings-page__key">
              Default rest<span className="settings-page__long"> time</span>
            </span>
            <span className="settings-page__hint">Between sets</span>
          </div>
          <div className="settings-page__stepper">
            <button
              type="button"
              aria-label="Decrease rest time"
              disabled={restSeconds <= MIN_REST_SECONDS}
              onClick={() => changeRest(-REST_STEP_SECONDS)}
            >
              <Minus size={18} aria-hidden="true" />
            </button>
            <output aria-label="Default rest time in seconds">
              {restSeconds} <small>sec</small>
            </output>
            <button
              type="button"
              aria-label="Increase rest time"
              disabled={restSeconds >= MAX_REST_SECONDS}
              onClick={() => changeRest(REST_STEP_SECONDS)}
            >
              <Plus size={18} aria-hidden="true" />
            </button>
          </div>
        </div>
        {canVibrate() ? (
          <div className="settings-page__row">
            <div className="settings-page__text">
              <span className="settings-page__key">Vibration</span>
              <span className="settings-page__hint">
                <span className="settings-page__long">
                  Completed set, finished workout and end of rest, on phones that support it
                </span>
                <span className="settings-page__short">Sets, finish and rest end</span>
              </span>
            </div>
            <Switch label="Vibration" checked={haptics} onChange={changeHaptics} />
          </div>
        ) : null}
        <div className="settings-page__row">
          <div className="settings-page__text">
            <span className="settings-page__key">Rest on lock screen</span>
            <span className="settings-page__hint">
              <span className="settings-page__long">
                Shows the rest timer on the lock screen and Dynamic Island. iOS allows only one media source, so music
                from other apps pauses while it runs. Leave it off to keep your music playing.
              </span>
              <span className="settings-page__short">Lock screen and Dynamic Island, pauses other music</span>
            </span>
          </div>
          <Switch label="Rest on lock screen" checked={lockScreen} onChange={changeLockScreen} />
        </div>
        <TrainingLevelPicker value={trainingLevel} onChange={changeLevel} />
      </div>
      <p className="settings-page__status" role="status" data-status={status}>
        {STATUS_TEXT[status]}
      </p>
    </section>
  )
}

function DataSection() {
  const { showToast } = useToast()
  const [busy, setBusy] = useState<'json' | 'csv' | null>(null)

  const download = async (kind: 'json' | 'csv') => {
    setBusy(kind)
    try {
      const blob = await (kind === 'json' ? downloadExport() : downloadSetsCsv())
      saveBlob(blob, kind === 'json' ? 'gymrat-export.json' : 'gymrat-sets.csv')
    } catch (error) {
      showToast('error', friendlyErrorMessage(error))
    } finally {
      setBusy(null)
    }
  }

  return (
    <section className="settings-page__section" aria-labelledby="settings-data">
      <h2 id="settings-data">Data</h2>
      <div className="settings-page__group">
        <div className="settings-page__row">
          <div className="settings-page__text">
            <span className="settings-page__key">Export everything</span>
            <span className="settings-page__hint">Profile, workouts, split and every session with its sets (JSON)</span>
          </div>
          <Button
            variant="secondary"
            size="sm"
            loading={busy === 'json'}
            aria-label="Download JSON"
            disabled={busy !== null}
            onClick={() => download('json')}
          >
            Download<span className="settings-page__long"> JSON</span>
          </Button>
        </div>
        <div className="settings-page__row">
          <div className="settings-page__text">
            <span className="settings-page__key">Export sets</span>
            <span className="settings-page__hint">One row per logged set, opens in a spreadsheet (CSV)</span>
          </div>
          <Button
            variant="secondary"
            size="sm"
            loading={busy === 'csv'}
            aria-label="Download CSV"
            disabled={busy !== null}
            onClick={() => download('csv')}
          >
            Download<span className="settings-page__long"> CSV</span>
          </Button>
        </div>
      </div>
    </section>
  )
}

interface PasswordErrors {
  current?: string
  next?: string
  confirm?: string
  form?: string
}

const DELETE_PATIENCE_MS = 30_000
const WRONG_CURRENT_PASSWORD_CODE = 'BLException_UsersService_InvalidPassword'
const SAME_PASSWORD = 'Choose a password that differs from the current one.'
const CURRENT_PASSWORD_REFUSED = 'Check your current password.'
const NEW_PASSWORD_REFUSED = 'This password can’t be used. Choose another one.'

function PasswordForm({ onCancel, onChanged }: { onCancel: () => void; onChanged: () => void }) {
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [errors, setErrors] = useState<PasswordErrors>({})
  const [saving, setSaving] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const found: PasswordErrors = {
      current: validateLoginPassword(current),
      next: validateNewPassword(next) ?? (next === current ? SAME_PASSWORD : undefined),
      confirm: confirm === next ? undefined : 'The passwords do not match.',
    }
    setErrors(found)
    if (found.current || found.next || found.confirm) {
      return
    }
    setSaving(true)
    try {
      await changePassword(current, next)
      onChanged()
    } catch (error) {
      if (error instanceof ApiError && error.code === WRONG_CURRENT_PASSWORD_CODE) {
        setErrors({ current: friendlyErrorMessage(error) })
      } else if (error instanceof ApiError && error.fieldErrors.length > 0) {
        const mapped: PasswordErrors = {}
        for (const { property } of error.fieldErrors) {
          if (property.toLowerCase() === 'currentpassword') {
            mapped.current = CURRENT_PASSWORD_REFUSED
          } else if (property.toLowerCase() === 'newpassword') {
            mapped.next = NEW_PASSWORD_REFUSED
          }
        }
        setErrors(mapped.current || mapped.next ? mapped : { form: friendlyErrorMessage(error) })
      } else {
        setErrors({ form: friendlyErrorMessage(error) })
      }
      setSaving(false)
    }
  }

  return (
    <form className="settings-page__form" onSubmit={submit} noValidate>
      <Input
        label="Current password"
        type="password"
        autoComplete="current-password"
        value={current}
        error={errors.current}
        onChange={(event) => setCurrent(event.target.value)}
      />
      <Input
        label="New password"
        type="password"
        autoComplete="new-password"
        value={next}
        error={errors.next}
        onChange={(event) => setNext(event.target.value)}
      />
      <Input
        label="Confirm new password"
        type="password"
        autoComplete="new-password"
        value={confirm}
        error={errors.confirm}
        onChange={(event) => setConfirm(event.target.value)}
      />
      {errors.form ? (
        <p className="settings-page__form-error" role="alert">
          {errors.form}
        </p>
      ) : null}
      <div className="settings-page__actions">
        <Button variant="secondary" size="sm" onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" size="sm" loading={saving}>
          Update password
        </Button>
      </div>
    </form>
  )
}

function AccountSection() {
  const { logout } = useAuth()
  const { showToast } = useToast()
  const navigate = useNavigate()
  const [changing, setChanging] = useState(false)

  const passwordChanged = () => {
    logout()
    showToast('success', 'Password changed. Log in again with the new one.')
    void navigate('/login')
  }

  return (
    <section className="settings-page__section" aria-labelledby="settings-account">
      <h2 id="settings-account">Account</h2>
      <div className="settings-page__group">
        <button
          type="button"
          className="settings-page__row settings-page__row--button"
          aria-expanded={changing}
          onClick={() => setChanging((open) => !open)}
        >
          <span className="settings-page__key">Change password</span>
          <ChevronRight
            size={18}
            aria-hidden="true"
            className={changing ? 'settings-page__chevron--open' : undefined}
          />
        </button>
        {changing ? <PasswordForm onCancel={() => setChanging(false)} onChanged={passwordChanged} /> : null}
        <button type="button" className="settings-page__row settings-page__row--button" onClick={logout}>
          <span className="settings-page__key">Log out</span>
          <ChevronRight size={18} aria-hidden="true" />
        </button>
      </div>
      <p className="settings-page__note">Changing your password signs you out on every device, including this one.</p>
    </section>
  )
}

function DeleteDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { logout } = useAuth()
  const { showToast } = useToast()
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string>()
  const [deleting, setDeleting] = useState(false)
  const [slow, setSlow] = useState(false)
  const openRef = useRef(open)

  useEffect(() => {
    openRef.current = open
  }, [open])

  useEffect(() => {
    if (!deleting) {
      return
    }
    const timer = window.setTimeout(() => setSlow(true), DELETE_PATIENCE_MS)
    return () => {
      window.clearTimeout(timer)
      setSlow(false)
    }
  }, [deleting])

  const close = () => {
    if (deleting && !slow) {
      return
    }
    setPassword('')
    setError(undefined)
    onClose()
  }

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const problem = validateLoginPassword(password)
    setError(problem)
    if (problem) {
      return
    }
    setDeleting(true)
    try {
      await deleteAccount(password)
      setPassword('')
      logout()
      showToast('success', 'Your account was deleted.')
    } catch (failure) {
      if (openRef.current) {
        setError(friendlyErrorMessage(failure))
      } else {
        setPassword('')
        setError(undefined)
        showToast('error', 'Your account could not be deleted. Try again.')
      }
      setDeleting(false)
    }
  }

  return (
    <Modal open={open} title="Delete your account?" onClose={close}>
      <form className="settings-page__dialog" onSubmit={submit} noValidate>
        <p>This permanently deletes:</p>
        <ul>
          <li>Your profile and settings</li>
          <li>All workouts and your split</li>
          <li>Every session and logged set</li>
          <li>Coach suggestions</li>
        </ul>
        <Input
          label="Enter your current password to confirm"
          type="password"
          autoComplete="current-password"
          value={password}
          error={error}
          onChange={(event) => setPassword(event.target.value)}
        />
        <div className="settings-page__actions">
          <Button variant="secondary" size="sm" onClick={close} disabled={deleting && !slow}>
            Cancel
          </Button>
          <Button type="submit" variant="danger" size="sm" loading={deleting}>
            Delete account
          </Button>
        </div>
        {deleting ? (
          <p className="settings-page__form-error settings-page__form-error--quiet" role="status">
            {slow
              ? 'This is taking longer than expected. You can close this window; the deletion may still finish.'
              : 'Deleting your account…'}
          </p>
        ) : null}
      </form>
    </Modal>
  )
}

function DangerSection() {
  const [confirming, setConfirming] = useState(false)

  return (
    <section className="settings-page__section" aria-labelledby="settings-danger">
      <h2 id="settings-danger" className="settings-page__danger-title">
        Danger zone
      </h2>
      <div className="settings-page__group settings-page__group--danger">
        <div className="settings-page__row settings-page__row--danger">
          <div className="settings-page__text">
            <span className="settings-page__key">Delete account</span>
            <span className="settings-page__hint">
              Permanently removes your profile, workouts, split, sessions and coach suggestions. This cannot be undone.
            </span>
          </div>
          <Button variant="danger" size="sm" onClick={() => setConfirming(true)}>
            Delete account
          </Button>
        </div>
      </div>
      <DeleteDialog open={confirming} onClose={() => setConfirming(false)} />
    </section>
  )
}

export function SettingsPage() {
  const { user } = useAuth()
  if (!user) {
    return null
  }

  return (
    <main className="page settings-page">
      <BackButton />
      <header className="page__header">
        <h1>Settings</h1>
      </header>
      <ProfileSection user={user} />
      <PreferencesSection user={user} />
      <DataSection />
      <AccountSection />
      <DangerSection />
    </main>
  )
}
