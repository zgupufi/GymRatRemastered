import { EFFORT_OPTIONS, effortLabel } from '../Execution/sets'

export interface EffortZone {
  rirMin: number
  rirMax: number
}

export const DEFAULT_EFFORT_ZONE: EffortZone = { rirMin: 1, rirMax: 3 }

const OPEN_ENDED_RIR = 3

function repsLeft(rir: number): string {
  return rir === OPEN_ENDED_RIR ? `${rir}+` : String(rir)
}

export function effortZoneKey({ rirMin, rirMax }: EffortZone): string {
  return `${rirMin}-${rirMax}`
}

export function effortZoneLabel({ rirMin, rirMax }: EffortZone): string {
  return rirMin === rirMax
    ? `${effortLabel(rirMin)} · ${repsLeft(rirMin)} left`
    : `${effortLabel(rirMax)}–${effortLabel(rirMin)} · ${repsLeft(rirMax)} to ${rirMin} left`
}

const SINGLE_ZONES: EffortZone[] = EFFORT_OPTIONS.map(({ value }) => ({ rirMin: value, rirMax: value }))

const RANGE_ZONES: EffortZone[] = [2, 1, 0].flatMap((rirMin) =>
  EFFORT_OPTIONS.filter(({ value }) => value > rirMin).map(({ value }) => ({ rirMin, rirMax: value })),
)

export const EFFORT_ZONE_GROUPS = [
  { label: 'One effort', zones: SINGLE_ZONES },
  { label: 'Range', zones: RANGE_ZONES },
]

export function effortZoneFromKey(key: string): EffortZone {
  const [rirMin, rirMax] = key.split('-').map(Number)
  return { rirMin, rirMax }
}
