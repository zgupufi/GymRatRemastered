namespace GymRatService.Service.Progression;

public sealed record ScoredSet(LoggedSet Set, SetQuality Quality, bool IsBackOffOrDrop, SetEstimate? Estimate);
