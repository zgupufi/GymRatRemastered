import { screen, within } from '@testing-library/react'

export function setButton(number: number): HTMLElement {
  const editor = screen.queryByRole('group', { name: `Set ${number}` })
  return editor
    ? within(editor).getByRole('button', { name: /^(Log|Enter|Check) / })
    : screen.getByRole('button', { name: `Complete set ${number}` })
}
