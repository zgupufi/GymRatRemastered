using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record ModifiedTarget(ProgressionTarget Target, ProgressionSettings Settings, IReadOnlyList<TargetModifier> Modifiers);
