import { useEffect, useId, useRef, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { AnimatePresence, motion } from 'motion/react'
import { X } from 'lucide-react'
import { spring } from '../../lib/motion'
import './Modal.css'

const FOCUSABLE =
  'a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), [tabindex]:not([tabindex="-1"])'

interface ModalProps {
  open: boolean
  title: string
  onClose: () => void
  dirty?: boolean
  children: ReactNode
}

function holdsInput(field: Element): boolean {
  if (field instanceof HTMLInputElement && field.type !== 'checkbox' && field.type !== 'radio') {
    return field.value !== ''
  }
  if (field instanceof HTMLTextAreaElement) {
    return field.value !== ''
  }
  return true
}

export function Modal({ open, title, onClose, dirty = false, children }: ModalProps) {
  const titleId = useId()
  const panelRef = useRef<HTMLDivElement>(null)
  const onCloseRef = useRef(onClose)
  const editedFields = useRef(new Set<Element>())
  const pressedScrim = useRef<boolean | null>(null)

  useEffect(() => {
    onCloseRef.current = onClose
  })

  const dirtyRef = useRef(dirty)
  useEffect(() => {
    dirtyRef.current = dirty
  }, [dirty])
  const hasUnsavedInput = () =>
    dirtyRef.current || [...editedFields.current].some((field) => field.isConnected && holdsInput(field))

  useEffect(() => {
    if (!open) {
      return
    }
    const edited = editedFields.current
    const previouslyFocused = document.activeElement instanceof HTMLElement ? document.activeElement : null
    const previousOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    panelRef.current?.focus()
    return () => {
      document.body.style.overflow = previousOverflow
      edited.clear()
      previouslyFocused?.focus()
    }
  }, [open])

  useEffect(() => {
    if (!open) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        if (!hasUnsavedInput()) {
          onCloseRef.current()
        }
        return
      }
      if (event.key !== 'Tab' || !panelRef.current) {
        return
      }
      const focusable = Array.from(panelRef.current.querySelectorAll<HTMLElement>(FOCUSABLE))
      if (focusable.length === 0) {
        event.preventDefault()
        return
      }
      const first = focusable[0]
      const last = focusable[focusable.length - 1]
      const active = document.activeElement
      if (event.shiftKey && (active === first || active === panelRef.current)) {
        event.preventDefault()
        last.focus()
      } else if (!event.shiftKey && active === last) {
        event.preventDefault()
        first.focus()
      }
    }
    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [open])

  return createPortal(
    <AnimatePresence>
      {open ? (
        <motion.div
          className="modal__scrim"
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          transition={spring}
          onPointerDown={(event) => {
            pressedScrim.current = event.target === event.currentTarget
          }}
          onClick={(event) => {
            const pressedElsewhere = pressedScrim.current === false
            pressedScrim.current = null
            if (event.target === event.currentTarget && !pressedElsewhere && !hasUnsavedInput()) {
              onClose()
            }
          }}
        >
          <motion.div
            ref={panelRef}
            className="modal__panel"
            role="dialog"
            aria-modal="true"
            aria-labelledby={titleId}
            tabIndex={-1}
            initial={{ opacity: 0, scale: 0.96, y: 16 }}
            animate={{ opacity: 1, scale: 1, y: 0 }}
            exit={{ opacity: 0, scale: 0.96, y: 16 }}
            transition={spring}
            onClick={(event) => {
              pressedScrim.current = null
              event.stopPropagation()
            }}
            onInput={(event) => editedFields.current.add(event.target as Element)}
          >
            <header className="modal__header">
              <h3 id={titleId}>{title}</h3>
              <button type="button" className="modal__close" aria-label="Close" onClick={onClose}>
                <X size={16} aria-hidden="true" />
              </button>
            </header>
            {children}
          </motion.div>
        </motion.div>
      ) : null}
    </AnimatePresence>,
    document.body,
  )
}
