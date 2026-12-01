import { useEffect, useId, useLayoutEffect, useRef, useState, type MouseEvent, type SubmitEvent } from 'react'
import { motion } from 'motion/react'
import type { PendingRating } from '../../api/sessions'
import { press, spring } from '../../lib/motion'
import { NumberInput } from '../ui/NumberInput'
import { formatDuration, MAXIMUM_MINUTES, MINIMUM_MINUTES, parseMinutes } from './ratingText'
import { useSessionRating } from './useSessionRating'
import './SessionRating.css'

const MAXIMUM_RPE = 10
const ARRIVAL_TAP_GUARD_MS = 500
const SCALE = Array.from({ length: MAXIMUM_RPE + 1 }, (_, value) => value)
const ANCHORS: Record<number, string> = { 0: 'rest', 5: 'hard', 10: 'maximum' }

function focusPageHeading(from: HTMLElement | null): void {
  const heading = from?.closest('main')?.querySelector('h1')
  heading?.setAttribute('tabindex', '-1')
  heading?.focus({ preventScroll: true })
}

interface SessionRatingCardProps {
  sessionId: string
  recordedDurationSeconds: NonNullable<PendingRating['recordedDurationSeconds']>
  durationNeedsCheck: boolean
  description: string
  onEngage: () => void
  onSkip: () => void
  onExpired: () => void
}

export function SessionRatingCard({
  sessionId,
  recordedDurationSeconds,
  durationNeedsCheck,
  description,
  onEngage,
  onSkip,
  onExpired,
}: SessionRatingCardProps) {
  const { rpe, minutes, rate, correctDuration } = useSessionRating(sessionId, onExpired)
  const [editing, setEditing] = useState(false)
  const [editingDuration, setEditingDuration] = useState(durationNeedsCheck)
  const [durationSkipped, setDurationSkipped] = useState(false)
  const [text, setText] = useState('')
  const [invalid, setInvalid] = useState(false)
  const titleId = useId()
  const inputId = useId()
  const errorId = useId()
  const container = useRef<HTMLDivElement>(null)
  const ownsFocus = useRef(false)
  const arrivedAt = useRef(0)
  const durationMissing = durationNeedsCheck && minutes === undefined && !durationSkipped
  const open = rpe === null || editing || durationMissing
  const recordedMinutes = Math.max(MINIMUM_MINUTES, Math.round(recordedDurationSeconds / 60))
  const shownMinutes = minutes ?? (durationNeedsCheck ? null : recordedMinutes)

  useLayoutEffect(() => {
    arrivedAt.current = performance.now()
  }, [])

  useEffect(() => {
    if (ownsFocus.current) {
      container.current?.querySelector<HTMLElement>('[data-rating-focus]')?.focus({ preventScroll: true })
    }
  }, [open, editingDuration])

  const dismiss = () => {
    if (rpe === null) {
      if (ownsFocus.current) {
        focusPageHeading(container.current)
      }
      onSkip()
      return
    }
    setEditing(false)
    setDurationSkipped(true)
    setEditingDuration(false)
  }

  const ignoreEarlyTap = (event: MouseEvent) => {
    if (event.detail > 0 && performance.now() - arrivedAt.current < ARRIVAL_TAP_GUARD_MS) {
      event.preventDefault()
      event.stopPropagation()
    }
  }

  const submitDuration = (event: SubmitEvent) => {
    event.preventDefault()
    const parsed = parseMinutes(text)
    if (parsed === null) {
      setInvalid(true)
      return
    }
    setInvalid(false)
    setEditingDuration(false)
    setEditing(false)
    correctDuration(parsed)
  }

  const editDuration = () => {
    onEngage()
    setText(shownMinutes === null ? '' : String(shownMinutes))
    setInvalid(false)
    setEditingDuration(true)
  }

  return (
    <div
      ref={container}
      onClickCapture={ignoreEarlyTap}
      onFocus={() => {
        ownsFocus.current = true
      }}
      onBlur={(event) => {
        ownsFocus.current = event.currentTarget.contains(event.relatedTarget)
      }}
    >
      {open ? (
        <section className="session-rating" aria-labelledby={titleId}>
          <div className="session-rating__head">
            <h2 id={titleId}>How hard was the whole session?</h2>
            <motion.button
              type="button"
              className="session-rating__dismiss"
              whileTap={press}
              transition={spring}
              onClick={dismiss}
            >
              {editing && !durationMissing ? 'Keep' : 'Skip'}
            </motion.button>
          </div>
          <p className="session-rating__description">{description}</p>
          <div className="session-rating__scale" role="group" aria-labelledby={titleId}>
            {SCALE.map((value) => (
              <motion.button
                key={value}
                type="button"
                className="session-rating__option"
                aria-label={`${value} of ${MAXIMUM_RPE}${value in ANCHORS ? `, ${ANCHORS[value]}` : ''}`}
                aria-pressed={rpe === value}
                data-rating-focus={!editingDuration && value === (rpe ?? 0) ? true : undefined}
                whileTap={press}
                transition={spring}
                onClick={() => {
                  onEngage()
                  setEditing(false)
                  rate(value)
                }}
              >
                {value}
              </motion.button>
            ))}
          </div>
          <p className="session-rating__anchors">0 is rest, 5 is hard, 10 is your maximum.</p>
          {editingDuration ? (
            <form className="session-rating__edit" noValidate onSubmit={submitDuration}>
              {durationNeedsCheck && minutes === undefined ? (
                <p className="session-rating__warning">
                  The timer ran for {formatDuration(recordedMinutes)}. How long did you actually train?
                </p>
              ) : null}
              <label htmlFor={inputId}>Minutes trained</label>
              <div className="session-rating__field">
                <NumberInput
                  id={inputId}
                  aria-label="Minutes trained"
                  aria-invalid={invalid || undefined}
                  aria-describedby={invalid ? errorId : undefined}
                  data-rating-focus={true}
                  min={MINIMUM_MINUTES}
                  max={MAXIMUM_MINUTES}
                  value={text}
                  onValueChange={(value) => {
                    onEngage()
                    setText(value)
                  }}
                />
                <span aria-hidden="true">min</span>
                <motion.button type="submit" whileTap={press} transition={spring}>
                  Set
                </motion.button>
              </div>
              {invalid ? (
                <p id={errorId} className="session-rating__error" role="alert">
                  Enter {MINIMUM_MINUTES} to {MAXIMUM_MINUTES} minutes.
                </p>
              ) : null}
            </form>
          ) : (
            <div className="session-rating__duration">
              <span>
                Duration <b>{shownMinutes === null ? 'not set' : formatDuration(shownMinutes)}</b>
                {rpe === null && minutes !== undefined ? <small>Saved when you rate.</small> : null}
              </span>
              <motion.button
                type="button"
                aria-label="Change duration"
                whileTap={press}
                transition={spring}
                onClick={editDuration}
              >
                Change
              </motion.button>
            </div>
          )}
        </section>
      ) : (
        <div className="session-rating-summary">
          <span role="status">
            Session effort{' '}
            <b>
              {rpe} of {MAXIMUM_RPE}
            </b>
          </span>
          <motion.button
            type="button"
            aria-label="Change session effort"
            data-rating-focus
            whileTap={press}
            transition={spring}
            onClick={() => setEditing(true)}
          >
            Change
          </motion.button>
        </div>
      )}
    </div>
  )
}
