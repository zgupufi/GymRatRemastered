import { describe, expect, it } from 'vitest'
import { dayNumber, formatDate, formatFullDate, niceDomain, pickLabelIndexes, smoothPath } from './chartMath'

describe('chartMath', () => {
  it('formats dates without shifting the day', () => {
    expect(formatDate('2026-11-07')).toBe('7 Nov')
    expect(formatFullDate('2026-11-07')).toBe('7 Nov 2026')
  })

  it('builds a domain that covers the values with round ticks', () => {
    const domain = niceDomain([82, 108])

    expect(domain.min).toBeLessThanOrEqual(82)
    expect(domain.max).toBeGreaterThanOrEqual(108)
    expect(domain.ticks.length).toBeGreaterThanOrEqual(4)
    expect(domain.ticks[0]).toBe(domain.min)
  })

  it('handles a flat series', () => {
    const domain = niceDomain([60, 60])

    expect(domain.min).toBeLessThan(60)
    expect(domain.max).toBeGreaterThan(60)
  })

  it('never goes below zero', () => {
    expect(niceDomain([0, 5]).min).toBe(0)
  })

  it('draws a single point and a monotone curve', () => {
    expect(smoothPath([{ x: 1, y: 2 }])).toBe('M1,2')
    const path = smoothPath([
      { x: 0, y: 10 },
      { x: 10, y: 5 },
      { x: 20, y: 5 },
      { x: 30, y: 0 },
    ])
    expect(path.startsWith('M0,10')).toBe(true)
    expect(path.match(/C/g)).toHaveLength(3)
  })

  it('keeps the best value under the top line', () => {
    expect(niceDomain([50, 55]).ticks).toEqual([48, 50, 52, 54, 56])
    for (let start = 20; start <= 200; start += 1) {
      for (let gain = 1; gain <= 60; gain += 1) {
        const domain = niceDomain([start, start + gain])

        expect(domain.max).toBeGreaterThanOrEqual(start + gain)
        expect(domain.ticks.length).toBeLessThanOrEqual(5)
      }
    }
  })

  it.each([
    [
      [60, 80, 80.25],
      [0, 1, 2],
    ],
    [
      [80, 100, 101],
      [0, 1, 2],
    ],
    [
      [100, 105, 105.5],
      [0, 3, 93],
    ],
  ])('never draws the curve outside the two points of a piece for %j', (values, days) => {
    const points = values.map((value, index) => ({ x: days[index], y: value }))
    const [start, ...segments] = smoothPath(points).split(' C')
    const [startX, startY] = start.slice(1).split(',').map(Number)
    let x0 = startX
    let y0 = startY
    for (const segment of segments) {
      const [c1, c2, end] = segment.split(' ').map((pair) => pair.split(',').map(Number))
      const [c1x, c1y] = c1
      const [c2x, c2y] = c2
      const [x1, y1] = end
      const low = Math.min(y0, y1)
      const high = Math.max(y0, y1)
      for (let t = 0; t <= 1; t += 0.01) {
        const mix = (a: number, b: number, c: number, d: number) =>
          (1 - t) ** 3 * a + 3 * (1 - t) ** 2 * t * b + 3 * (1 - t) * t ** 2 * c + t ** 3 * d
        expect(mix(y0, c1y, c2y, y1)).toBeGreaterThanOrEqual(low - 1e-9)
        expect(mix(y0, c1y, c2y, y1)).toBeLessThanOrEqual(high + 1e-9)
        expect(mix(x0, c1x, c2x, x1)).toBeGreaterThanOrEqual(x0 - 1e-9)
      }
      x0 = x1
      y0 = y1
    }
  })

  it('draws a two point curve', () => {
    expect(
      smoothPath([
        { x: 0, y: 0 },
        { x: 3, y: 3 },
      ]),
    ).toBe('M0,0 C1,1 2,2 3,3')
  })

  it('counts whole days without summer time shifting them', () => {
    expect(dayNumber('2026-03-29') - dayNumber('2026-03-28')).toBe(1)
    expect(dayNumber('2026-10-26') - dayNumber('2026-10-25')).toBe(1)
  })

  it('picks labels by distance on the axis and keeps them apart', () => {
    expect(pickLabelIndexes([0, 100, 200], 5, 50)).toEqual([0, 1, 2])
    expect(pickLabelIndexes([0, 10, 20, 30, 400], 5, 50)).toEqual([0, 4])
    expect(pickLabelIndexes([0, 1], 5, 50)).toEqual([0, 1])
    expect(pickLabelIndexes([0], 5, 50)).toEqual([0])
  })
})
