namespace GymRatService.Service.Progression;

public sealed record SetAdjustmentTrigger(int RepsInReserve, int? LighterUpToReps, int? HeavierFromReps, bool FlagsEarlyLimit);
