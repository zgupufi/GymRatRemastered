namespace GymRatService.Service.Progression;

public enum StrengthConfidenceReason
{
    NoEstimate,
    FewSessions,
    EffortDataNotUsed,
    LimitedSessions,
    SparseEffortData,
    LowerBoundOnly,
    NoHighQualitySets,
    InconsistentSessions,
}
