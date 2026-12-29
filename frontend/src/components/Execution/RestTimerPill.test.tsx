import { act, render, screen } from '@testing-library/react'
import { MotionGlobalConfig } from 'motion/react'
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { expectNoA11yViolations } from '../../test/a11y'
import { restOverAgo } from '../../lib/clock'
import { RestTimerPill } from './RestTimerPill'

const noop = () => undefined

describe('RestTimerPill', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })
  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })
  beforeEach(() => {
    vi.useFakeTimers()
  })
  afterEach(() => {
    vi.useRealTimers()
  })

  it('keeps the status empty during the rest and says rest over at the end', () => {
    const { rerender } = render(
      <RestTimerPill remaining={30} finishedAt={null} onExtend={noop} onReduce={noop} onSkip={noop} />,
    )
    expect(screen.getByRole('status')).toBeEmptyDOMElement()

    rerender(<RestTimerPill remaining={null} finishedAt={Date.now()} onExtend={noop} onReduce={noop} onSkip={noop} />)

    expect(screen.getByRole('status')).toHaveTextContent('Rest over')
  })

  it('counts the time since the rest ended and stops at ten minutes', () => {
    render(
      <RestTimerPill remaining={null} finishedAt={Date.now() - 40_000} onExtend={noop} onReduce={noop} onSkip={noop} />,
    )
    const timer = screen.getByRole('timer', { name: 'Rest timer' })
    expect(timer).toHaveTextContent('Rest over, 00:40 ago')

    act(() => {
      vi.advanceTimersByTime(20_000)
    })
    expect(timer).toHaveTextContent('Rest over, 01:00 ago')
    expect(screen.getByRole('status')).toHaveTextContent(/^Rest over$/)
    expect(restOverAgo(0, 700_000)).toBe('Rest over, over 10 min ago')
  })

  it('has no accessibility violations', async () => {
    vi.useRealTimers()
    render(<RestTimerPill remaining={null} finishedAt={Date.now()} onExtend={noop} onReduce={noop} onSkip={noop} />)
    await expectNoA11yViolations()
  })
})
