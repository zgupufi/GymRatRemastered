import { describe, expect, it } from 'vitest'
import { offerReason, type DeloadOffer } from './deloadText'

const offer = (extra: Partial<DeloadOffer>): DeloadOffer => ({
  trigger: 'StallAfterRelief',
  sets: 1,
  weightKg: 100,
  reps: 8,
  rirMin: 3,
  rirMax: 4,
  ...extra,
})

describe('offerReason', () => {
  it('does not mention lighter training when the sets could not be cut', () => {
    expect(offerReason(offer({ withoutLighterWeek: true }))).toBe('No clear progress over several sessions.')
  })

  it('keeps the usual text otherwise', () => {
    expect(offerReason(offer({}))).toBe('Progress is still flat after lighter training.')
  })
})
