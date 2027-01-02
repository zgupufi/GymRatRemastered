namespace GymRatService.Common.DTOs.Targets;

public sealed record SetAdjustmentTriggerDto(int RepsInReserve, int? LighterUpToReps, int? HeavierFromReps, bool FlagsEarlyLimit);
