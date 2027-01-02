namespace GymRatService.Service.Progression;

public static class WeightGrid
{
    public static decimal Round(decimal weightKg, decimal anchorKg, decimal stepKg)
    {
        var steps = (weightKg - anchorKg) / stepKg;
        var nearest = Math.Abs(steps - Math.Truncate(steps)) == 0.5m ? Math.Truncate(steps) : Math.Round(steps);

        return anchorKg + nearest * stepKg;
    }

    public static decimal Floor(decimal weightKg, decimal anchorKg, decimal stepKg) =>
        anchorKg + Math.Floor((weightKg - anchorKg) / stepKg) * stepKg;

    public static decimal Ceiling(decimal weightKg, decimal anchorKg, decimal stepKg) =>
        anchorKg + Math.Ceiling((weightKg - anchorKg) / stepKg) * stepKg;
}
