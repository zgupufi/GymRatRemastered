using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachRecentCardDto(SuggestionKind Kind, string Change, SuggestionStatus Status, DateOnly Date);
