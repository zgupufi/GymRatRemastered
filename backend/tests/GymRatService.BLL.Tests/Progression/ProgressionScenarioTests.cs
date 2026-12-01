using System.Globalization;
using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class ProgressionScenarioTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    public static TheoryData<string, string, string> Scenarios() => new()
    {
        { "no history", "8 x Pick NoHistory", "8 x Pick NoHistory" },
        { "10, 8, 6 reps at one weight, once", "60 x 8 Hold", "60 x 9 AddRep" },
        { "10, 8, 6 reps at one weight, twice", "60 x 8 Stalled", "60 x 8 Hold" },
        { "10, 8, 6 reps at one weight, three times", "60 x 8 Stalled", "60 x 8 Stalled" },
        { "heavy single before the working sets", "100 x 9 AddRep", "100 x 9 AddRep" },
        { "heavy top set before the back-offs", "60 x 11 AddRep", "70 x 9 AddRep" },
        { "missing RIR at the top of the range", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight" },
        { "missing RIR inside the range", "60 x 11 AddRep", "60 x 11 AddRep" },
        { "lighter day chosen by the user", "90 x 11 AddRep", "90 x 11 AddRep" },
        { "one collapse to failure after exact estimates", "100 x 8 Hold", "100 x 8 Hold" },
        { "two collapses to failure after exact estimates", "100 x 8 Stalled", "97.5 x 8 Stalled LoadReduced" },
        { "collapse after lower-bound estimates", "100 x 8 Hold", "100 x 8 Hold" },
        { "every set at failure at the top", "60 x 12 Hold", "60 x 12 Hold" },
        { "one set at failure among sets in the zone", "60 x 12 Hold", "62.5 x 8 IncreaseWeight" },
        { "typing mistake of 600 kg", "60 x 11 AddRep", "60 x 11 AddRep" },
        { "easier than a 0 to 2 zone", "100 x 11 AddRep", "102.5 x 8 IncreaseWeight" },
        { "bodyweight", "0 x 15 AddRep", "0 x 15 AddRep" },
        { "warm-up before the working sets", "60 x 11 AddRep", "60 x 11 AddRep" },
        { "weight logged in pounds", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight" },
    };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Calculate_GivesTheReviewedTarget_ForARealisticHistory(string scenario, string oldTarget, string newTarget)
    {
        // Arrange
        var settings = scenario == "easier than a 0 to 2 zone"
            ? new ProgressionSettings(8, 12, 2.5m, 0, 2)
            : new ProgressionSettings(8, 12, 2.5m);
        var sessions = History(scenario)
            .Select((sets, index) => new ExerciseSession(FirstDay.AddDays(index * 3), sets))
            .ToList();

        // Act
        var target = ProgressionCalculator.Calculate(settings, StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default));

        // Assert
        Assert.NotEmpty(oldTarget);
        Assert.Equal(newTarget, Describe(target));
    }

    private static string Describe(ProgressionTarget target)
    {
        var weight = target.WeightKg?.ToString("0.##", CultureInfo.InvariantCulture);
        var load = weight is null ? $"{target.Reps} x Pick" : $"{weight} x {target.Reps}";
        var reduced = target.Details.Contains(TargetReasonDetail.LoadReduced) ? " LoadReduced" : "";

        return $"{load} {target.Reason}{reduced}";
    }

    private static List<LoggedSet[]> History(string scenario)
    {
        var falling = Sets(60, null, 10, 8, 6);

        return scenario switch
        {
            "no history" => [],
            "10, 8, 6 reps at one weight, once" => [falling],
            "10, 8, 6 reps at one weight, twice" => [falling, falling],
            "10, 8, 6 reps at one weight, three times" => [falling, falling, falling],
            "heavy single before the working sets" => [[.. Sets(110, 1, 1), .. Sets(100, 2, 8, 8, 8)]],
            "heavy top set before the back-offs" => [[.. Sets(70, 2, 8), .. Sets(60, 2, 10, 10)]],
            "missing RIR at the top of the range" => [Sets(60, null, 12, 12, 12)],
            "missing RIR inside the range" => [Sets(60, null, 9, 9, 9), Sets(60, null, 10, 10, 10)],
            "lighter day chosen by the user" => Then(4, Sets(100, 2, 10, 10, 10), Sets(90, 3, 10, 10, 10)),
            "one collapse to failure after exact estimates" => Then(4, Sets(100, 2, 9, 9, 9), Sets(100, 0, 6, 5, 5)),
            "two collapses to failure after exact estimates" => [.. Then(4, Sets(100, 2, 9, 9, 9), Sets(100, 0, 6, 5, 5)), Sets(100, 0, 6, 5, 5)],
            "collapse after lower-bound estimates" => Then(4, Sets(100, 3, 9, 9, 9), Sets(100, null, 6, 5, 5)),
            "every set at failure at the top" => [Sets(60, 0, 12, 12, 12)],
            "one set at failure among sets in the zone" => [[.. Sets(60, 2, 12, 12), .. Sets(60, 0, 12)]],
            "typing mistake of 600 kg" => [[.. Sets(60, null, 10), .. Sets(600, null, 10), .. Sets(60, null, 10)]],
            "easier than a 0 to 2 zone" => Then(4, Sets(100, 3, 10, 10, 10), Sets(100, 3, 10, 10, 10)),
            "bodyweight" => [Sets(0, null, 15, 14)],
            "warm-up before the working sets" => [[.. Sets(40, null, 10), .. Sets(60, 2, 10, 10, 10)]],
            "weight logged in pounds" => [Sets(61.23m, 2, 12)],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null),
        };
    }

    private static List<LoggedSet[]> Then(int times, LoggedSet[] repeated, LoggedSet[] last) =>
        [.. Enumerable.Repeat(repeated, times), last];

    private static LoggedSet[] Sets(decimal weightKg, int? repsInReserve, params int[] reps) =>
        reps.Select(value => new LoggedSet(value, weightKg, repsInReserve)).ToArray();
}
