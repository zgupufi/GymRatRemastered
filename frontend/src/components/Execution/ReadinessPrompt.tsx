import { useEffect, useId, useRef, useState } from 'react'
import { motion } from 'motion/react'
import { press, spring } from '../../lib/motion'

const READINESS_LABELS = ['Drained', 'Tired', 'Okay', 'Good', 'Great']

interface ReadinessPromptProps {
  value: number | null
  onSelect: (value: number) => void
  onSkip: () => void
}

export function ReadinessPrompt({ value, onSelect, onSkip }: ReadinessPromptProps) {
  const [editing, setEditing] = useState(false)
  const titleId = useId()
  const container = useRef<HTMLDivElement>(null)
  const ownsFocus = useRef(false)
  const asking = value === null || editing

  useEffect(() => {
    if (ownsFocus.current) {
      container.current?.querySelector<HTMLElement>('[data-readiness-focus]')?.focus({ preventScroll: true })
    }
  }, [asking])

  return (
    <div
      ref={container}
      onFocus={() => {
        ownsFocus.current = true
      }}
      onBlur={(event) => {
        ownsFocus.current = event.currentTarget.contains(event.relatedTarget)
      }}
    >
      {asking ? (
        <div className="readiness" role="group" aria-labelledby={titleId}>
          <div className="readiness__head">
            <strong id={titleId}>How ready do you feel?</strong>
            <motion.button
              type="button"
              className="readiness__dismiss"
              whileTap={press}
              transition={spring}
              onClick={() => (value === null ? onSkip() : setEditing(false))}
            >
              {value === null ? 'Skip' : 'Keep'}
            </motion.button>
          </div>
          <div className="readiness__scale">
            {READINESS_LABELS.map((label, position) => {
              const option = position + 1
              return (
                <motion.button
                  key={option}
                  type="button"
                  className="readiness__option"
                  aria-label={`${option} of ${READINESS_LABELS.length}, ${label}`}
                  aria-pressed={value === option}
                  data-readiness-focus={option === (value ?? 1) ? true : undefined}
                  whileTap={press}
                  transition={spring}
                  onClick={() => {
                    setEditing(false)
                    onSelect(option)
                  }}
                >
                  <b>{option}</b>
                  <small>{label}</small>
                </motion.button>
              )
            })}
          </div>
        </div>
      ) : (
        <div className="readiness-summary">
          <span>
            Readiness{' '}
            <b>
              {value} · {READINESS_LABELS[value - 1]}
            </b>
          </span>
          <motion.button
            type="button"
            aria-label="Change readiness"
            data-readiness-focus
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
