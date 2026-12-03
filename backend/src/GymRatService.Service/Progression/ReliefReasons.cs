using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class ReliefReasons
{
    public static bool Contains(ProgressionReason? reason) =>
        reason is ProgressionReason.ReducedVolume or ProgressionReason.ReducedLoadAndVolume or ProgressionReason.Deload;
}
