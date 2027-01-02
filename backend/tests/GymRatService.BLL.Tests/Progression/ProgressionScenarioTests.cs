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
        { "10, 8, 6 reps at one weight, three times", "60 x 8 Stalled", "60 x 8 Hold" },
        { "heavy single before the working sets", "100 x 9 AddRep", "100 x 9 AddRep" },
        { "heavy top set before the back-offs", "60 x 11 AddRep", "70 x 9 AddRep" },
        { "missing RIR at the top of the range", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight" },
        { "missing RIR inside the range", "60 x 11 AddRep", "60 x 11 AddRep" },
        { "lighter day chosen by the user", "90 x 11 AddRep", "92.5 x 8 IncreaseWeight" },
        { "one collapse to failure after exact estimates", "100 x 8 Hold", "100 x 8 Hold" },
        { "two collapses to failure after exact estimates", "100 x 8 Stalled", "97.5 x 8 Stalled LoadReduced" },
        { "collapse after lower-bound estimates", "100 x 8 Hold", "100 x 8 Hold" },
        { "every set at failure at the top", "60 x 12 Hold", "62.5 x 8 IncreaseWeight" },
        { "one set at failure among sets in the zone", "60 x 12 Hold", "62.5 x 8 IncreaseWeight" },
        { "typing mistake of 600 kg", "60 x 11 AddRep", "60 x 11 AddRep" },
        { "easier than a 0 to 2 zone", "100 x 11 AddRep", "102.5 x 8 IncreaseWeight" },
        { "bodyweight", "0 x 15 AddRep", "0 x 15 AddRep" },
        { "warm-up before the working sets", "60 x 11 AddRep", "60 x 11 AddRep" },
        { "weight logged in pounds", "62.5 x 8 IncreaseWeight", "63.73 x 8 IncreaseWeight" },
        { "one top set then two failures at a lighter load, once", "97.5 x 8 Hold", "100 x 8 Hold" },
        { "one top set then two failures at a lighter load, twice", "97.5 x 8 Stalled", "100 x 8 Hold" },
        { "one top set then two failures at a lighter load, three times", "97.5 x 8 Stalled", "95 x 8 Hold LoadReduced" },
        { "one top set then missed reps without effort", "95 x 8 Hold", "100 x 8 Hold" },
        { "one top set then failures after a large drop", "85 x 8 Hold", "100 x 8 Hold" },
        { "one top set then a single failure at a lighter load", "102.5 x 8 IncreaseWeight", "100 x 12 AddRep" },
        { "heavy triple before the working sets, once", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "heavy triple before the working sets, five times", "100 x 11 AddRep", "100 x 11 Stalled" },
        { "heavy triple before the working sets without effort, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "heavy triple after the working sets", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "empty bar warm-up before one heavy working set", "20 x 9 AddRep", "105 x 9 AddRep" },
        { "105 kg set before heavier-rep missed sets at 100", "100 x 8 Hold", "105 x 8 Hold" },
        { "missed sets then as many missed lighter sets", "100 x 8 Hold", "100 x 8 Hold" },
        { "115 kg triple before missed working sets, once", "100 x 8 Hold", "100 x 8 Hold" },
        { "115 kg triple after missed working sets, once", "100 x 8 Hold", "100 x 8 Hold" },
        { "failed 115 kg triple and failed working sets, once", "100 x 8 Hold", "100 x 8 Hold" },
        { "115 kg triple before missed sets without effort, once", "100 x 8 Hold", "100 x 8 Hold" },
        { "110 kg triple before missed sets at failure, once", "100 x 8 Hold", "100 x 8 Hold" },
        { "120 kg five at failure before missed sets at failure, once", "100 x 8 Hold", "100 x 8 Hold" },
        { "missed sets then four sets below 70 percent", "100 x 8 Hold", "100 x 8 Hold" },
        { "missed sets then as many sets more than 10 percent lighter", "100 x 8 Hold", "100 x 8 Hold" },
        { "as many lighter sets done before missed sets", "100 x 8 Hold", "100 x 8 Hold" },
        { "112.5 kg triple before the working sets, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "112.5 kg triple after the working sets, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "115 kg triple before the working sets, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "115 kg triple after the working sets, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "120 kg triple before the working sets, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "120 kg triple after the working sets, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "120 kg five without effort before the working sets, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "missed working sets then a finisher at 60, once", "100 x 8 Hold", "100 x 8 Hold" },
        { "missed working sets then a finisher at 60, three times", "100 x 8 Stalled", "95 x 8 Hold LoadReduced" },
        { "missed working sets without effort then a finisher at 50", "100 x 8 Hold", "100 x 8 Hold" },
        { "failed working sets then a failed finisher at 40", "100 x 8 Hold", "100 x 8 Hold" },
        { "missed working sets then a cool-down at 40", "100 x 8 Hold", "100 x 8 Hold" },
        { "missed working sets then one drop set at 92.5", "100 x 8 Hold", "100 x 8 Hold" },
        { "sets at the top then a drop set to failure, three times", "102.5 x 8 IncreaseWeight", "102.5 x 8 IncreaseWeight" },
        { "sets inside the range then a drop set to failure, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "sets inside the range then a short light set, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "10, 8, 6 reps at one weight without effort, five times", "60 x 8 Stalled", "60 x 8 Hold" },
        { "one top set then two failures at a lighter load, four times", "97.5 x 8 Stalled", "95 x 8 Stalled LoadReduced" },
        { "missed working sets then a finisher at 60, four times", "100 x 8 Stalled", "95 x 8 Stalled LoadReduced" },
        { "same reps in the zone, three times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "same reps in the zone, four times", "100 x 11 AddRep", "100 x 11 Stalled" },
        { "same reps rated easy, six times", "100 x 11 AddRep", "102.5 x 8 IncreaseWeight" },
        { "same reps without effort, six times", "100 x 11 AddRep", "100 x 11 AddRep" },
        { "one more rep after three flat sessions", "100 x 12 AddRep", "100 x 12 AddRep" },
        { "same sets at the top at failure, four times", "100 x 12 Stalled", "102.5 x 8 IncreaseWeight" },
        { "two sessions of falling reps at high effort", "100 x 9 AddRep", "100 x 9 Stalled" },
        { "first sessions after a weight increase", "102.5 x 10 AddRep", "102.5 x 10 AddRep" },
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

    public static TheoryData<string, TrainingLevel, BodyRegion, ExerciseMechanic, string> PersonalisedScenarios()
    {
        var data = new TheoryData<string, TrainingLevel, BodyRegion, ExerciseMechanic, string>();

        foreach (var (scenario, beginnerSquat, beginnerBench, beginnerCurl, intermediateSquat, advancedBench) in new[]
        {
            ("top of the range at target effort, three times", "65 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight"),
            ("heavy top of the range at target effort, three times", "105 x 8 IncreaseWeight", "105 x 8 IncreaseWeight", "102.5 x 8 IncreaseWeight", "102.5 x 8 IncreaseWeight", "102.5 x 8 IncreaseWeight"),
            ("missing RIR at the top of the range", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight", "62.5 x 8 IncreaseWeight"),
            ("same reps in the zone, four times", "100 x 11 AddRep", "100 x 11 Stalled", "100 x 11 Stalled", "100 x 11 AddRep", "100 x 11 AddRep"),
            ("same reps in the zone, five times", "100 x 11 Stalled", "100 x 11 Stalled", "100 x 11 Stalled", "100 x 11 Stalled", "100 x 11 Stalled"),
            ("two sessions of falling reps at high effort", "100 x 9 Stalled", "100 x 9 Stalled", "100 x 9 Stalled", "100 x 9 Stalled", "100 x 9 Stalled"),
        })
        {
            data.Add(scenario, TrainingLevel.Beginner, BodyRegion.Lower, ExerciseMechanic.Compound, beginnerSquat);
            data.Add(scenario, TrainingLevel.Beginner, BodyRegion.Upper, ExerciseMechanic.Compound, beginnerBench);
            data.Add(scenario, TrainingLevel.Beginner, BodyRegion.Upper, ExerciseMechanic.Isolation, beginnerCurl);
            data.Add(scenario, TrainingLevel.Intermediate, BodyRegion.Lower, ExerciseMechanic.Compound, intermediateSquat);
            data.Add(scenario, TrainingLevel.Advanced, BodyRegion.Upper, ExerciseMechanic.Compound, advancedBench);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(PersonalisedScenarios))]
    public void Calculate_GivesThePersonalisedTarget_ForALevelAndClass(
        string scenario, TrainingLevel level, BodyRegion region, ExerciseMechanic mechanic, string expected)
    {
        // Arrange
        var sessions = History(scenario)
            .Select((sets, index) => new ExerciseSession(FirstDay.AddDays(index * 3), sets))
            .ToList();
        var rules = ProgressionRules.Default.PersonalisedFor(level, new ExerciseClassProfile(region, mechanic));

        // Act
        var target = ProgressionCalculator.Calculate(
            new ProgressionSettings(8, 12, 2.5m), StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default), rules);

        // Assert
        Assert.Equal(expected, Describe(target));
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
            "10, 8, 6 reps at one weight without effort, five times" => [.. Enumerable.Repeat(falling, 5)],
            "one top set then two failures at a lighter load, four times" => [.. Enumerable.Repeat(TopThenFailures(97.5m, 0, 6, 5), 4)],
            "missed working sets then a finisher at 60, four times" => [.. Enumerable.Repeat(MissedThen(1, Sets(60, 1, 12)), 4)],
            "same reps in the zone, three times" => [.. Enumerable.Repeat(Sets(100, 2, 10, 10, 10), 3)],
            "top of the range at target effort, three times" => [.. Enumerable.Repeat(Sets(60, 2, 12, 12, 12), 3)],
            "heavy top of the range at target effort, three times" => [.. Enumerable.Repeat(Sets(100, 2, 12, 12, 12), 3)],
            "same reps in the zone, five times" => [.. Enumerable.Repeat(Sets(100, 2, 10, 10, 10), 5)],
            "same reps in the zone, four times" => [.. Enumerable.Repeat(Sets(100, 2, 10, 10, 10), 4)],
            "same reps rated easy, six times" => [.. Enumerable.Repeat(Sets(100, 3, 10, 10, 10), 6)],
            "same reps without effort, six times" => [.. Enumerable.Repeat(Sets(100, null, 10, 10, 10), 6)],
            "one more rep after three flat sessions" => Then(3, Sets(100, 2, 10, 10, 10), Sets(100, 2, 11, 11, 11)),
            "same sets at the top at failure, four times" => [.. Enumerable.Repeat(Sets(100, 0, 12, 12, 12), 4)],
            "two sessions of falling reps at high effort" => [Sets(100, 1, 10, 10, 10), Sets(100, 1, 9, 9, 9), Sets(100, 1, 8, 8, 8)],
            "first sessions after a weight increase" => [.. Enumerable.Repeat(Sets(100, 2, 12, 12, 12), 3), Sets(102.5m, 2, 8, 8, 8), Sets(102.5m, 2, 9, 9, 9)],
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
            "one top set then two failures at a lighter load, once" => [TopThenFailures(97.5m, 0, 6, 5)],
            "one top set then two failures at a lighter load, twice" => [.. Enumerable.Repeat(TopThenFailures(97.5m, 0, 6, 5), 2)],
            "one top set then two failures at a lighter load, three times" => [.. Enumerable.Repeat(TopThenFailures(97.5m, 0, 6, 5), 3)],
            "one top set then missed reps without effort" => [[.. Sets(100, null, 12), .. Sets(95, null, 5, 4)]],
            "one top set then failures after a large drop" => [TopThenFailures(85, 0, 5, 4)],
            "one top set then a single failure at a lighter load" => [TopThenFailures(97.5m, 0, 6)],
            "heavy triple before the working sets, once" => [HeavyTriple(2)],
            "heavy triple before the working sets, five times" => [.. Enumerable.Repeat(HeavyTriple(2), 5)],
            "heavy triple before the working sets without effort, three times" => [.. Enumerable.Repeat(HeavyTriple(null), 3)],
            "heavy triple after the working sets" => [[.. Sets(100, 2, 10, 10, 10), .. Sets(110, 1, 3)]],
            "empty bar warm-up before one heavy working set" => [[.. Sets(20, null, 10, 8), .. Sets(105, 1, 8)]],
            "missed working sets then a finisher at 60, once" => [MissedThen(1, Sets(60, 1, 12))],
            "missed working sets then a finisher at 60, three times" => [.. Enumerable.Repeat(MissedThen(1, Sets(60, 1, 12)), 3)],
            "missed working sets without effort then a finisher at 50" => [MissedThen(null, Sets(50, null, 15))],
            "failed working sets then a failed finisher at 40" => [[.. Sets(100, 0, 8, 7, 7), .. Sets(40, 0, 15)]],
            "missed working sets then a cool-down at 40" => [MissedThen(1, Sets(40, null, 10))],
            "missed working sets then one drop set at 92.5" => [MissedThen(1, Sets(92.5m, 1, 10))],
            "sets at the top then a drop set to failure, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 2, 12, 12, 12), .. Sets(70, 0, 10)], 3)],
            "sets inside the range then a drop set to failure, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 2, 10, 10, 10), .. Sets(70, 0, 10)], 3)],
            "sets inside the range then a short light set, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 2, 10, 10, 10), .. Sets(40, null, 6)], 3)],
            "112.5 kg triple before the working sets, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(112.5m, 1, 3), .. Sets(100, 2, 10, 10, 10)], 3)],
            "112.5 kg triple after the working sets, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 2, 10, 10, 10), .. Sets(112.5m, 1, 3)], 3)],
            "115 kg triple before the working sets, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(115m, 1, 3), .. Sets(100, 2, 10, 10, 10)], 3)],
            "115 kg triple after the working sets, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 2, 10, 10, 10), .. Sets(115m, 1, 3)], 3)],
            "120 kg triple before the working sets, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(120m, 1, 3), .. Sets(100, 2, 10, 10, 10)], 3)],
            "120 kg triple after the working sets, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 2, 10, 10, 10), .. Sets(120m, 1, 3)], 3)],
            "120 kg five without effort before the working sets, three times" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(120, null, 5), .. Sets(100, null, 10, 10, 10)], 3)],
            "115 kg triple before missed working sets, once" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(115, 1, 3), .. Sets(100, 1, 7, 7, 7)], 1)],
            "115 kg triple after missed working sets, once" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 1, 7, 7, 7), .. Sets(115, 1, 3)], 1)],
            "failed 115 kg triple and failed working sets, once" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(115, 0, 3), .. Sets(100, 0, 7, 6, 6)], 1)],
            "115 kg triple before missed sets without effort, once" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(115, null, 3), .. Sets(100, null, 8, 7, 7)], 1)],
            "110 kg triple before missed sets at failure, once" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(110, 1, 3), .. Sets(100, 0, 7, 7, 7)], 1)],
            "120 kg five at failure before missed sets at failure, once" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(120, 0, 5), .. Sets(100, 0, 6, 6, 6)], 1)],
            "missed sets then four sets below 70 percent" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 1, 7, 7, 7), .. Sets(60, 1, 12, 12, 12, 12)], 1)],
            "missed sets then as many sets more than 10 percent lighter" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(100, 1, 7, 7, 7), .. Sets(85, 1, 12, 12, 12)], 1)],
            "as many lighter sets done before missed sets" => [.. Enumerable.Repeat<LoggedSet[]>([.. Sets(92.5m, 1, 10, 10, 10), .. Sets(100, 1, 7, 7, 7)], 1)],
            "105 kg set before heavier-rep missed sets at 100" => [[.. Sets(105, 1, 7), .. Sets(100, 1, 6, 6, 6)]],
            "missed sets then as many missed lighter sets" => [[.. Sets(100, 1, 7, 7, 7), .. Sets(92.5m, 1, 7, 7, 7)]],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null),
        };
    }

    private static LoggedSet[] TopThenFailures(decimal lighterKg, int repsInReserve, params int[] reps) =>
        [.. Sets(100, 1, 12), .. Sets(lighterKg, repsInReserve, reps)];

    private static LoggedSet[] MissedThen(int? repsInReserve, LoggedSet[] finisher) =>
        [.. Sets(100, repsInReserve, 7, 7, 7), .. finisher];

    private static LoggedSet[] HeavyTriple(int? repsInReserve) =>
        [.. Sets(110, repsInReserve - 1, 3), .. Sets(100, repsInReserve, 10, 10, 10)];

    private static List<LoggedSet[]> Then(int times, LoggedSet[] repeated, LoggedSet[] last) =>
        [.. Enumerable.Repeat(repeated, times), last];

    private static LoggedSet[] Sets(decimal weightKg, int? repsInReserve, params int[] reps) =>
        reps.Select(value => new LoggedSet(value, weightKg, repsInReserve)).ToArray();
}
