import type { CoachSuggestion } from '../../api/coach'
import { offerReason } from '../Deload/deloadText'

type Pattern = NonNullable<CoachSuggestion['pattern']>
type Evidence = NonNullable<CoachSuggestion['evidence']>

const HEADLINES: Record<Pattern, string> = {
  StalledAtLimit: 'Stalled while your sets are hard',
  Stalled: 'Stalled',
  DecliningAtLimit: 'Going down while you often reach Max',
  FrequentFailure: 'Often at Max effort',
  DeloadOffered: 'The app offers a deload',
  RepeatedJointAche: 'You noted joint ache or soreness again',
}

export function patternHeadline(pattern: Pattern): string {
  return HEADLINES[pattern] ?? 'A pattern in your logs'
}

function trendLine(pattern: Pattern, evidence: Evidence): string | null {
  if (pattern === 'RepeatedJointAche') {
    return 'You flagged joint ache or soreness on this exercise in 2 of your last 3 sessions. A variation may load the joints differently. The app cannot tell what causes it; a doctor or physiotherapist can.'
  }
  if (pattern === 'DeloadOffered') {
    return evidence.deload ? offerReason(evidence.deload) : null
  }
  if (pattern === 'DecliningAtLimit') {
    return 'Your latest session was below your earlier ones.'
  }
  if (pattern === 'FrequentFailure') {
    return null
  }
  return evidence.repeatedDeclines
    ? 'Your recent sessions went down while the effort stayed high.'
    : `No clear progress over ${evidence.comparableSessions} comparable sessions.`
}

function failureLine(evidence: Evidence): string | null {
  if (evidence.failureSets === 0) {
    return null
  }
  const verb = evidence.failureSets === 1 ? 'was' : 'were'
  return `${evidence.failureSets} of ${evidence.setsWithEffort} sets with effort in the last ${evidence.failureWindowDays} days ${verb} Max.`
}

export function evidenceLines(pattern: Pattern, evidence: Evidence): string[] {
  return [
    trendLine(pattern, evidence),
    failureLine(evidence),
    evidence.risingLoad ? 'Your training load was up in the last 7 days.' : null,
  ].filter((line): line is string => line !== null)
}
