namespace GymRatService.Service.Progression;

public enum StrengthConfidenceReason
{
    NoEstimate,
    FewSessions,
    NoEffortData,
    LimitedSessions,
    SparseEffortData,
    LowerBoundOnly,
    NoHighQualitySets,
    InconsistentSessions,
}
