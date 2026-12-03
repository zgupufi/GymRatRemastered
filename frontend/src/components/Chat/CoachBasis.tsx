import type { CoachSuggestion } from '../../api/coach'
import { evidenceLines, patternHeadline } from './coachBasisText'

export function CoachBasis({ suggestion }: { suggestion: CoachSuggestion }) {
  const { basis, pattern, evidence, userMessage } = suggestion

  if (basis === 'Pattern' && pattern) {
    return (
      <div className="coach__basis">
        <span className="coach__basis-tag">From your training</span>
        <p className="coach__basis-headline">{patternHeadline(pattern)}</p>
        {evidence ? evidenceLines(pattern, evidence).map((line) => <p key={line}>{line}</p>) : null}
        {evidence?.confidence ? (
          <p className="coach__basis-confidence">
            Confidence: <strong>{evidence.confidence}</strong>
          </p>
        ) : null}
      </div>
    )
  }

  if (basis === 'UserRequest') {
    return (
      <div className="coach__basis">
        <span className="coach__basis-tag coach__basis-tag--request">Your request</span>
        {suggestion.kind === 'ReplaceExercises' ? null : <p>No pattern in your logs supports this change.</p>}
        {userMessage ? <blockquote>{userMessage}</blockquote> : null}
        {evidence?.confidence ? (
          <p className="coach__basis-confidence">
            Confidence in your logs: <strong>{evidence.confidence}</strong>
          </p>
        ) : null}
      </div>
    )
  }

  return null
}
