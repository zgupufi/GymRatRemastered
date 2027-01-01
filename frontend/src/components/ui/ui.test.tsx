import { act, fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { useState } from 'react'
import { Button } from './Button'
import { Input } from './Input'
import { Modal } from './Modal'
import { NumberInput } from './NumberInput'
import { SegmentedControl } from './SegmentedControl'
import { Spinner } from './Spinner'
import { Switch } from './Switch'
import { ToastProvider } from './Toast'
import { useToast } from './ToastContext'

function ToastTrigger() {
  const { showToast } = useToast()
  return (
    <>
      <button onClick={() => showToast('success', 'Saved')}>ok</button>
      <button onClick={() => showToast('error', 'Failed')}>fail</button>
    </>
  )
}

function ModalHarness({ onClose }: { onClose: () => void }) {
  return (
    <Modal open title="Choose workout" onClose={onClose}>
      <p>Body</p>
    </Modal>
  )
}

function NumberHarness() {
  const [value, setValue] = useState('')
  return <NumberInput aria-label="Weight" value={value} onValueChange={setValue} />
}

function DecimalHarness() {
  const [value, setValue] = useState('')
  return <NumberInput decimal aria-label="Weight" value={value} onValueChange={setValue} />
}

describe('ui components', () => {
  it('lets a whole-number field give up the focus on the mouse wheel and keeps its value', async () => {
    render(<NumberHarness />)
    const field = screen.getByRole('spinbutton', { name: 'Weight' })
    await userEvent.type(field, '4')

    fireEvent.wheel(field, { deltaY: 100 })

    expect(field).not.toHaveFocus()
    expect(field).toHaveValue(4)
  })

  it('keeps the focus of a decimal field on the mouse wheel', async () => {
    render(<DecimalHarness />)
    const field = screen.getByRole('textbox', { name: 'Weight' })
    await userEvent.type(field, '4')

    fireEvent.wheel(field, { deltaY: 100 })

    expect(field).toHaveFocus()
  })

  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('does not fire a disabled button', async () => {
    const onClick = vi.fn()
    render(
      <Button disabled onClick={onClick}>
        Save
      </Button>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(onClick).not.toHaveBeenCalled()
  })

  it('shows an inline error on an input and links it to the field', () => {
    render(<Input label="Password" error="Use at least 8 characters." />)

    const input = screen.getByLabelText('Password')

    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(input).toHaveAccessibleDescription('Use at least 8 characters.')
  })

  it('blocks the keys that make no sense in a number field', async () => {
    render(<NumberHarness />)
    const input = screen.getByRole('spinbutton', { name: 'Weight' })

    await userEvent.type(input, '1e+-.,2')

    expect(input).toHaveValue(12)
  })

  it('accepts one separator and two decimals in decimal mode', async () => {
    const user = userEvent.setup()
    render(<DecimalHarness />)
    const input = screen.getByRole('textbox', { name: 'Weight' })

    await user.type(input, '62.55')
    expect(input).toHaveValue('62.55')
    await user.type(input, '7')
    expect(input).toHaveValue('62.55')

    await user.clear(input)
    await user.type(input, '62,5')
    expect(input).toHaveValue('62.5')
    expect(input).toHaveAttribute('inputmode', 'decimal')

    await user.type(input, '.-e')
    expect(input).toHaveValue('62.5')
  })

  it('tidies a trailing or lone separator on blur', async () => {
    const user = userEvent.setup()
    render(<DecimalHarness />)
    const input = screen.getByRole('textbox', { name: 'Weight' })

    await user.type(input, '62.')
    await user.tab()
    expect(input).toHaveValue('62')

    await user.clear(input)
    await user.type(input, '.')
    await user.tab()
    expect(input).toHaveValue('')
  })

  it('switches the segmented control selection', async () => {
    const onChange = vi.fn()
    render(
      <SegmentedControl
        label="Weight unit"
        options={[
          { value: 'KG', label: 'KG' },
          { value: 'LBS', label: 'LBS' },
        ]}
        value="KG"
        onChange={onChange}
      />,
    )

    await userEvent.click(screen.getByRole('radio', { name: 'LBS' }))

    expect(screen.getByRole('radio', { name: 'KG' })).toBeChecked()
    expect(onChange).toHaveBeenCalledWith('LBS')
  })

  it('moves through the segmented control with the arrow keys', async () => {
    function Harness() {
      const [value, setValue] = useState('a')
      const options = ['a', 'b', 'c'].map((key) => ({ value: key, label: key }))
      return <SegmentedControl label="Letters" options={options} value={value} onChange={setValue} />
    }
    const user = userEvent.setup()
    render(<Harness />)

    await user.tab()
    expect(screen.getByRole('radio', { name: 'a' })).toHaveFocus()
    await user.keyboard('{ArrowRight}')
    expect(screen.getByRole('radio', { name: 'b' })).toHaveFocus()
    expect(screen.getByRole('radio', { name: 'b' })).toBeChecked()
    await user.keyboard('{ArrowLeft}{ArrowLeft}')
    expect(screen.getByRole('radio', { name: 'c' })).toBeChecked()
    await user.keyboard('{Home}')
    expect(screen.getByRole('radio', { name: 'a' })).toBeChecked()
    await user.tab()
    expect(document.body).toHaveFocus()
  })

  it('announces the spinner', () => {
    render(<Spinner label="Loading exercises…" />)

    expect(screen.getByRole('status')).toHaveTextContent('Loading exercises…')
  })

  it('closes the modal with the close button, escape and the scrim', async () => {
    const onClose = vi.fn()
    render(<ModalHarness onClose={onClose} />)

    expect(screen.getByRole('dialog', { name: 'Choose workout' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Close' }))
    await userEvent.keyboard('{Escape}')
    await userEvent.click(screen.getByRole('dialog').parentElement!)

    expect(onClose).toHaveBeenCalledTimes(3)
  })

  it('keeps typed text when the scrim is tapped, escape is pressed or a drag leaves a field', async () => {
    const onClose = vi.fn()
    render(
      <Modal open title="Edit sets" onClose={onClose}>
        <input aria-label="Reps" defaultValue="" />
        <NumberHarness />
        <select aria-label="Effort">
          <option>Easy</option>
          <option>Hard</option>
        </select>
      </Modal>,
    )
    const scrim = screen.getByRole('dialog').parentElement!

    await userEvent.type(screen.getByRole('textbox', { name: 'Reps' }), '8')
    await userEvent.click(scrim)
    await userEvent.keyboard('{Escape}')
    fireEvent.pointerDown(screen.getByRole('textbox', { name: 'Reps' }))
    fireEvent.click(scrim)

    expect(onClose).not.toHaveBeenCalled()
    await userEvent.click(screen.getByRole('button', { name: 'Close' }))
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('keeps a number field and a list protected too', async () => {
    const onClose = vi.fn()
    render(
      <Modal open title="Edit sets" onClose={onClose}>
        <NumberHarness />
        <select aria-label="Effort">
          <option>Easy</option>
          <option>Hard</option>
        </select>
      </Modal>,
    )
    const scrim = screen.getByRole('dialog').parentElement!

    await userEvent.type(screen.getByRole('spinbutton'), '5')
    await userEvent.click(scrim)
    expect(onClose).not.toHaveBeenCalled()
  })

  it('keeps a changed list protected', async () => {
    const onClose = vi.fn()
    render(
      <Modal open title="Edit sets" onClose={onClose}>
        <select aria-label="Effort">
          <option>Easy</option>
          <option>Hard</option>
        </select>
      </Modal>,
    )

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Effort' }), 'Hard')
    await userEvent.click(screen.getByRole('dialog').parentElement!)
    await userEvent.keyboard('{Escape}')

    expect(onClose).not.toHaveBeenCalled()
  })

  it('stays protected while the dialog says it holds changes and closes when it does not', async () => {
    const onClose = vi.fn()
    const view = render(
      <Modal open title="Edit" dirty onClose={onClose}>
        <button>Remove</button>
      </Modal>,
    )
    await userEvent.click(screen.getByRole('dialog').parentElement!)
    await userEvent.keyboard('{Escape}')
    expect(onClose).not.toHaveBeenCalled()

    view.rerender(
      <Modal open title="Edit" onClose={onClose}>
        <button>Remove</button>
      </Modal>,
    )
    await userEvent.click(screen.getByRole('dialog').parentElement!)
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('does not treat a field that was emptied again as unsaved input', async () => {
    const onClose = vi.fn()
    render(
      <Modal open title="Edit" onClose={onClose}>
        <input aria-label="Name" />
      </Modal>,
    )
    const field = screen.getByRole('textbox', { name: 'Name' })
    await userEvent.type(field, 'x')
    await userEvent.clear(field)

    await userEvent.keyboard('{Escape}')

    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('ignores a press that starts in the dialog and ends on the scrim', async () => {
    const onClose = vi.fn()
    render(<ModalHarness onClose={onClose} />)

    fireEvent.pointerDown(screen.getByText('Body'))
    fireEvent.click(screen.getByRole('dialog').parentElement!)

    expect(onClose).not.toHaveBeenCalled()
  })

  it('closes again when the edited field is no longer shown', async () => {
    const onClose = vi.fn()
    function Harness() {
      const [shown, setShown] = useState(true)
      return (
        <Modal open title="Edit" onClose={onClose}>
          {shown ? <input aria-label="Name" /> : null}
          <button onClick={() => setShown(false)}>hide</button>
        </Modal>
      )
    }
    render(<Harness />)
    await userEvent.type(screen.getByRole('textbox', { name: 'Name' }), 'x')
    await userEvent.click(screen.getByRole('dialog').parentElement!)
    expect(onClose).not.toHaveBeenCalled()

    await userEvent.click(screen.getByRole('button', { name: 'hide' }))
    await userEvent.click(screen.getByRole('dialog').parentElement!)

    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('keeps the modal open when its content is clicked', async () => {
    const onClose = vi.fn()
    render(<ModalHarness onClose={onClose} />)

    await userEvent.click(screen.getByText('Body'))

    expect(onClose).not.toHaveBeenCalled()
  })

  it('shows a toast and removes it after a few seconds', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    render(
      <ToastProvider>
        <ToastTrigger />
      </ToastProvider>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'ok' }))
    expect(await screen.findByText('Saved')).toBeInTheDocument()

    await act(async () => {
      await vi.advanceTimersByTimeAsync(3500)
    })

    expect(screen.queryByText('Saved')).not.toBeInTheDocument()
  })

  it('keeps an error toast for six seconds', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    render(
      <ToastProvider>
        <ToastTrigger />
      </ToastProvider>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'fail' }))
    expect(await screen.findByText('Failed')).toBeInTheDocument()

    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000)
    })
    expect(screen.getByText('Failed')).toBeInTheDocument()

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1500)
    })
    expect(screen.queryByText('Failed')).not.toBeInTheDocument()
  })

  it('replaces the current toast with a newer one', async () => {
    render(
      <ToastProvider>
        <ToastTrigger />
      </ToastProvider>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'ok' }))
    await userEvent.click(screen.getByRole('button', { name: 'fail' }))

    expect(await screen.findByText('Failed')).toBeInTheDocument()
  })

  it('keeps focus in a modal input while the parent re-renders with an inline onClose', async () => {
    function Harness() {
      const [text, setText] = useState('')
      return (
        <Modal open title="Rename" onClose={() => setText('')}>
          <input aria-label="Name" value={text} onChange={(event) => setText(event.target.value)} />
        </Modal>
      )
    }
    render(<Harness />)
    const input = screen.getByLabelText('Name')
    await userEvent.click(input)

    await userEvent.keyboard('abc')

    expect(input).toHaveValue('abc')
    expect(input).toHaveFocus()
  })

  it('traps tab inside the modal and locks body scroll', async () => {
    render(
      <>
        <button>outside</button>
        <Modal open title="Trap" onClose={() => undefined}>
          <button>inner</button>
        </Modal>
      </>,
    )

    expect(document.body.style.overflow).toBe('hidden')
    screen.getByRole('button', { name: 'Close' }).focus()
    await userEvent.tab()
    expect(screen.getByRole('button', { name: 'inner' })).toHaveFocus()
    await userEvent.tab()
    expect(screen.getByRole('button', { name: 'Close' })).toHaveFocus()
  })

  it('toggles a switch', async () => {
    function Harness() {
      const [on, setOn] = useState(false)
      return <Switch label="Notifications" checked={on} onChange={setOn} />
    }
    render(<Harness />)

    await userEvent.click(screen.getByRole('switch', { name: 'Notifications' }))

    expect(screen.getByRole('switch', { name: 'Notifications' })).toBeChecked()
  })

  it('disables a loading button and marks it busy', () => {
    render(<Button loading>Saving…</Button>)

    expect(screen.getByRole('button', { name: 'Saving…' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Saving…' })).toHaveAttribute('aria-busy', 'true')
  })

  it('announces an error toast as an alert', async () => {
    render(
      <ToastProvider>
        <ToastTrigger />
      </ToastProvider>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'fail' }))

    expect(await screen.findByText('Failed')).toBeInTheDocument()
    expect(screen.getByRole('alert')).toHaveTextContent('Failed')
  })
})
