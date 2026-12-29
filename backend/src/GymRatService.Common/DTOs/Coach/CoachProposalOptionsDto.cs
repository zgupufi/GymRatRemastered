using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachProposalOptionsDto(
    CoachPattern Pattern,
    IReadOnlyList<CoachChangeType> Changes,
    IReadOnlyList<CoachVariantDto>? Variants = null,
    decimal? SmallerStepKg = null);
