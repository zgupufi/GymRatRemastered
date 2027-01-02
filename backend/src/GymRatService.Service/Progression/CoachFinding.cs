using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record CoachFinding(CoachPattern? Pattern, CoachEvidenceDto Evidence);
