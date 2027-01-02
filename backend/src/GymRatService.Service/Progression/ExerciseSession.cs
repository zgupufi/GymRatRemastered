using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record ExerciseSession(
    DateTimeOffset StartedAt,
    IReadOnlyList<LoggedSet> SetsInPerformedOrder,
    ProgressionReason? ServedReason = null,
    bool HadJointAche = false,
    int? PlannedRepsMin = null);
