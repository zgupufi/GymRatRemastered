import { useState, type ComponentProps } from 'react'
import { Lock } from 'lucide-react'
import { Button } from '../ui/Button'
import { Input } from '../ui/Input'

type PasswordInputProps = Omit<
  ComponentProps<typeof Input>,
  'id' | 'type' | 'autoComplete' | 'name' | 'label' | 'icon' | 'action' | 'placeholder'
> & {
  autoComplete: 'current-password' | 'new-password'
}

export function PasswordInput({ autoComplete, ...props }: PasswordInputProps) {
  const [visible, setVisible] = useState(false)
  const action = visible ? 'Hide' : 'Show'

  return (
    <Input
      {...props}
      id={autoComplete}
      label="Password"
      type={visible ? 'text' : 'password'}
      name="password"
      autoComplete={autoComplete}
      placeholder="••••••••"
      icon={<Lock size={20} />}
      action={
        <Button
          variant="secondary"
          aria-controls={autoComplete}
          aria-label={`${action} password`}
          onClick={() => setVisible((current) => !current)}
        >
          {action}
        </Button>
      }
    />
  )
}
