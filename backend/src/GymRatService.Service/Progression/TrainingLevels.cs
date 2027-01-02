using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class TrainingLevels
{
    public const TrainingLevel Default = TrainingLevel.Intermediate;

    public static TrainingLevel Effective(this TrainingLevel? level) => level ?? Default;
}
