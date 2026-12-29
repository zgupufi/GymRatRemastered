import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { EffortPicker } from './EffortPicker'

describe('EffortPicker', () => {
  it('shows only the chosen word on a rated logged set and opens the buttons on a tap', async () => {
    const onChange = vi.fn()
    const user = userEvent.setup()
    render(<EffortPicker setNumber={2} value={1} collapsible onChange={onChange} />)

    expect(screen.queryByRole('group', { name: 'Effort for set 2' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Effort: Hard, set 2' }))
    expect(screen.getByRole('group', { name: 'Effort for set 2' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Easy' })).toHaveFocus()

    await user.click(screen.getByRole('button', { name: 'Good' }))

    expect(onChange).toHaveBeenCalledWith(2)
    expect(screen.queryByRole('group', { name: 'Effort for set 2' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Effort: Hard, set 2' })).toHaveFocus()
  })

  it('keeps the visible words in the accessible name of the summary', () => {
    render(<EffortPicker setNumber={2} value={1} collapsible onChange={vi.fn()} />)

    const button = screen.getByRole('button', { name: /Effort: Hard/ })
    expect(button.getAttribute('aria-label')).toContain(button.textContent)
  })

  it('keeps the buttons open on the set logged last while it has no rating', async () => {
    const onChange = vi.fn()
    const user = userEvent.setup()
    render(<EffortPicker setNumber={3} value={null} collapsible openWhenUnrated onChange={onChange} />)

    await user.click(screen.getByRole('button', { name: 'Hard' }))

    expect(onChange).toHaveBeenCalledWith(1)
  })

  it('offers a single button for an older set without a rating', () => {
    render(<EffortPicker setNumber={1} value={null} collapsible onChange={vi.fn()} />)

    expect(screen.getByRole('button', { name: 'Rate effort, set 1' })).toHaveTextContent('Rate effort')
    expect(screen.queryByRole('group')).not.toBeInTheDocument()
  })

  it('always shows the four buttons on the open set', () => {
    render(<EffortPicker setNumber={1} value={3} onChange={vi.fn()} />)

    expect(screen.getAllByRole('button')).toHaveLength(4)
    expect(screen.getByRole('button', { name: 'Easy' })).toHaveAttribute('aria-pressed', 'true')
  })
})
