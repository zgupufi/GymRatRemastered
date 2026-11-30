import { useId, type InputHTMLAttributes, type ReactNode } from 'react'
import './Input.css'

interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  label?: string
  icon?: ReactNode
  action?: ReactNode
  error?: string
  hint?: string
  optional?: boolean
}

export function Input({ label, icon, action, error, hint, optional, id, className, ...rest }: InputProps) {
  const generatedId = useId()
  const inputId = id ?? generatedId
  const messageId = `${inputId}-message`
  const message = error ?? hint
  return (
    <div className={['field', className].filter(Boolean).join(' ')}>
      {label ? (
        <label className="field__label" htmlFor={inputId}>
          {label}
          {optional ? <span className="field__optional">optional</span> : null}
        </label>
      ) : null}
      <div className="field__row">
        <div className={`field__control${error ? ' field__control--error' : ''}`}>
          {icon ? (
            <span className="field__icon" aria-hidden="true">
              {icon}
            </span>
          ) : null}
          <input
            {...rest}
            id={inputId}
            className="field__input"
            aria-invalid={error ? true : undefined}
            aria-describedby={message ? messageId : undefined}
          />
        </div>
        {action}
      </div>
      {message ? (
        <p
          id={messageId}
          className={`field__message${error ? ' field__message--error' : ''}`}
          role={error ? 'alert' : undefined}
        >
          {message}
        </p>
      ) : null}
    </div>
  )
}
