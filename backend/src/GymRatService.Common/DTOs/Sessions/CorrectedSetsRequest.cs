namespace GymRatService.Common.DTOs.Sessions;

public sealed record CorrectedSetsRequest(
    IReadOnlyList<SessionSetRequest> Sets,
    IReadOnlyList<SessionSetRequest> PreviousSets,
    ServedTargetRequest? Target = null);
