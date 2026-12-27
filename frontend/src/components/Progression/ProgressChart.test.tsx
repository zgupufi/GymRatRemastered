import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { ProgressPoint } from '../../api/progress'
import { ProgressChart } from './ProgressChart'

const points: ProgressPoint[] = [
  { date: '2026-09-12', bestSet: { reps: 8, weightKg: 70 }, estimatedOneRepMax: 88.7, isLowConfidence: false },
  { date: '2026-10-10', bestSet: { reps: 6, weightKg: 80 }, estimatedOneRepMax: 96, isLowConfidence: false },
  { date: '2026-11-07', bestSet: { reps: 6, weightKg: 90 }, estimatedOneRepMax: 108, isLowConfidence: false },
]

describe('ProgressChart', () => {
  it('describes the chart and shows the latest session in the tooltip', () => {
    render(<ProgressChart exerciseName="Bench Press" points={points} />)

    expect(
      screen.getByRole('group', { name: 'Estimated one rep max of Bench Press over 3 sessions' }),
    ).toBeInTheDocument()
    expect(screen.getByText('7 Nov 2026')).toBeInTheDocument()
    expect(screen.getByText('90 kg × 6 reps')).toBeInTheDocument()
    expect(screen.getByText('108')).toBeInTheDocument()
  })

  it('moves the tooltip to the focused session', () => {
    render(<ProgressChart exerciseName="Bench Press" points={points} />)

    fireEvent.focus(screen.getByRole('button', { name: '12 Sep 2026, 88.75 kg estimated one rep max' }))

    expect(screen.getByText('12 Sep 2026')).toBeInTheDocument()
    expect(screen.getByText('70 kg × 8 reps')).toBeInTheDocument()
  })

  it('is one tab stop and moves between sessions with the arrow keys, Home and End', () => {
    render(<ProgressChart exerciseName="Bench Press" points={points} />)
    const buttons = screen.getAllByRole('button')
    expect(buttons.map((button) => button.getAttribute('tabindex'))).toEqual(['-1', '-1', '0'])

    fireEvent.keyDown(buttons[2], { key: 'ArrowLeft' })
    expect(screen.getByText('10 Oct 2026')).toBeInTheDocument()
    expect(buttons[1]).toHaveFocus()

    fireEvent.keyDown(buttons[1], { key: 'Home' })
    expect(screen.getByText('12 Sep 2026')).toBeInTheDocument()

    fireEvent.keyDown(buttons[0], { key: 'ArrowLeft' })
    expect(screen.getByText('12 Sep 2026')).toBeInTheDocument()

    fireEvent.keyDown(buttons[0], { key: 'End' })
    expect(screen.getByText('7 Nov 2026')).toBeInTheDocument()

    fireEvent.keyDown(buttons[2], { key: 'a' })
    expect(screen.getByText('7 Nov 2026')).toBeInTheDocument()
  })

  it('places sessions by date, so a long break looks long', () => {
    const dated = ['2026-09-01', '2026-09-08', '2026-09-15', '2026-12-14'].map((date, index) => ({
      date,
      bestSet: { reps: 6, weightKg: 80 + index },
      estimatedOneRepMax: 96 + index,
      isLowConfidence: false,
    }))
    const { container } = render(<ProgressChart exerciseName="Bench Press" points={dated} />)
    const xs = [...container.querySelectorAll('.progress-chart__focus')].map((circle) =>
      Number(circle.getAttribute('cx')),
    )

    expect((xs[3] - xs[2]) / (xs[1] - xs[0])).toBeCloseTo(90 / 7, 5)
  })

  it('follows the pointer across the plot', () => {
    const { container } = render(<ProgressChart exerciseName="Bench Press" points={points} />)
    const surface = container.querySelector('.progress-chart__surface') as SVGRectElement
    surface.getBoundingClientRect = () => ({ left: 0, width: 100 }) as DOMRect

    fireEvent.pointerMove(surface, { clientX: 50 })
    expect(screen.getByText('10 Oct 2026')).toBeInTheDocument()

    fireEvent.pointerDown(surface, { clientX: 0 })
    expect(screen.getByText('12 Sep 2026')).toBeInTheDocument()

    fireEvent.pointerMove(surface, { clientX: 500 })
    expect(screen.getByText('7 Nov 2026')).toBeInTheDocument()
  })

  it('falls back to the last session when the plot has no width', () => {
    const { container } = render(<ProgressChart exerciseName="Bench Press" points={points} />)
    const surface = container.querySelector('.progress-chart__surface') as SVGRectElement
    surface.getBoundingClientRect = () => ({ left: 0, width: 0 }) as DOMRect

    fireEvent.pointerMove(surface, { clientX: 10 })

    expect(screen.getByText('7 Nov 2026')).toBeInTheDocument()
  })

  it('shows the readout above the plot so it never covers the line', () => {
    const { container } = render(<ProgressChart exerciseName="Bench Press" points={points} />)

    const readout = container.querySelector('.progress-chart__tooltip') as HTMLElement
    const svg = container.querySelector('svg') as SVGSVGElement

    expect(readout.compareDocumentPosition(svg) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('labels a session estimated without effort data as lower confidence', () => {
    const lowConfidence = [...points.slice(0, 2), { ...points[2], isLowConfidence: true }]
    render(<ProgressChart exerciseName="Bench Press" points={lowConfidence} />)

    expect(screen.getByText('Rough estimate, no effort rating logged')).toBeInTheDocument()
    expect(
      screen.getByRole('button', {
        name: '7 Nov 2026, 108 kg estimated one rep max, rough estimate, no effort rating logged',
      }),
    ).toBeInTheDocument()
  })
})
