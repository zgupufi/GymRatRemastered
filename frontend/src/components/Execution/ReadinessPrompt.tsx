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
  const moveFocus = useRef(false)
  const asking = value === null || editing

  useEffect(() => {
    if (!moveFocus.current) {
      return
    }
    moveFocus.current = false
    container.current?.querySelector<HTMLElement>('[data-readiness-focus]')?.focus({ preventScroll: true })
  }, [asking])

  const setAsking = (next: boolean) => {
    moveFocus.current = true
    setEditing(next)
  }

  return (
    <div ref={container}>
      {asking ? (
        <div className="readiness" role="group" aria-labelledby={titleId}>
          <div className="readiness__head">
            <strong id={titleId}>How ready do you feel?</strong>
            <button
              type="button"
              className="readiness__dismiss"
              onClick={() => (value === null ? onSkip() : setAsking(false))}
            >
              {value === null ? 'Skip' : 'Keep'}
            </button>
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
                  data-readiness-focus={value === option ? true : undefined}
                  whileTap={press}
                  transition={spring}
                  onClick={() => {
                    setAsking(false)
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
          <button type="button" aria-label="Change readiness" data-readiness-focus onClick={() => setAsking(true)}>
            Change
          </button>
        </div>
      )}
    </div>
  )
}
