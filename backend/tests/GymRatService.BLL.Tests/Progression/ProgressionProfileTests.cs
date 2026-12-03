using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class ProgressionProfileTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private static readonly ProgressionSettings Settings = new(8, 12, 2.5m);

    private static readonly ProgressionRules BeginnerSquat = Rules(TrainingLevel.Beginner, BodyRegion.Lower, ExerciseMechanic.Compound);

    [Theory]
    [InlineData(TrainingLevel.Beginner, BodyRegion.Lower, ExerciseMechanic.Compound, 2, 0.10, 1)]
    [InlineData(TrainingLevel.Beginner, BodyRegion.Upper, ExerciseMechanic.Compound, 2, 0.05, 0)]
    [InlineData(TrainingLevel.Beginner, BodyRegion.Lower, ExerciseMechanic.Isolation, 1, 0, 0)]
    [InlineData(TrainingLevel.Beginner, BodyRegion.Upper, ExerciseMechanic.Isolation, 1, 0, 0)]
    [InlineData(TrainingLevel.Beginner, BodyRegion.Unknown, ExerciseMechanic.Unknown, 1, 0, 0)]
    [InlineData(TrainingLevel.Intermediate, BodyRegion.Lower, ExerciseMechanic.Compound, 1, 0, 1)]
    [InlineData(TrainingLevel.Intermediate, BodyRegion.Upper, ExerciseMechanic.Compound, 1, 0, 0)]
    [InlineData(TrainingLevel.Intermediate, BodyRegion.Lower, ExerciseMechanic.Isolation, 1, 0, 0)]
    [InlineData(TrainingLevel.Intermediate, BodyRegion.Upper, ExerciseMechanic.Isolation, 1, 0, 0)]
    [InlineData(TrainingLevel.Intermediate, BodyRegion.Unknown, ExerciseMechanic.Unknown, 1, 0, 0)]
    [InlineData(TrainingLevel.Advanced, BodyRegion.Lower, ExerciseMechanic.Compound, 1, 0, 1)]
    [InlineData(TrainingLevel.Advanced, BodyRegion.Upper, ExerciseMechanic.Compound, 1, 0, 1)]
    [InlineData(TrainingLevel.Advanced, BodyRegion.Lower, ExerciseMechanic.Isolation, 1, 0, 1)]
    [InlineData(TrainingLevel.Advanced, BodyRegion.Upper, ExerciseMechanic.Isolation, 1, 0, 1)]
    [InlineData(TrainingLevel.Advanced, BodyRegion.Unknown, ExerciseMechanic.Unknown, 1, 0, 1)]
    public void PersonalisedFor_AppliesTheProfileOfTheLevelAndClass(
        TrainingLevel level, BodyRegion region, ExerciseMechanic mechanic, int stepsUp, double jumpFraction, int extraFlatSessions)
    {
        // Act
        var rules = Rules(level, region, mechanic);

        // Assert
        Assert.Equal((stepsUp, (decimal)jumpFraction), (rules.MaximumStepsUp, rules.MaximumMultiStepIncreaseFraction));
        Assert.Equal(extraFlatSessions, rules.StallDetection.EarlierStalledReadingsForAFlatRun);
    }

    [Fact]
    public void PersonalisedFor_LeavesTheDefaultRules_ForAnIntermediateAndAnUnknownExercise()
    {
        // Act
        var rules = Rules(TrainingLevel.Intermediate, BodyRegion.Unknown, ExerciseMechanic.Unknown);

        // Assert
        Assert.Equal(ProgressionRules.Default, rules);
    }

    [Fact]
    public void PersonalisedFor_KeepsTwoStallReadingsAndALighterSessionInsideTheStrengthWindow()
    {
        // Arrange
        var profiles = ProgressionProfileSettings.Default;

        // Act
        var longest = Enum.GetValues<TrainingLevel>()
            .SelectMany(level => Enum.GetValues<BodyRegion>()
                .SelectMany(region => Enum.GetValues<ExerciseMechanic>()
                    .Select(mechanic => profiles.For(level, new ExerciseClassProfile(region, mechanic)).ExtraFlatSessions)))
            .Max();

        // Assert
        const int lighterSessions = 1;
        var needed = StallDetectionSettings.Default.FlatExposures + longest
            + ProgressionRules.Default.StallResponse.ConsecutiveStalledReadings - 1 + lighterSessions;
        Assert.True(needed <= StrengthStateSettings.Default.SessionWindow);
    }

    [Theory]
    [InlineData("100x12@2 100x12@2 100x12@2", 105)]
    [InlineData("100x12@2 100x12@2 100x12@3", 105)]
    [InlineData("100x12@2", 102.5)]
    [InlineData("100x12@1 100x12@1 100x12@1", 102.5)]
    [InlineData("100x12 100x12 100x12", 102.5)]
    [InlineData("100x12@2 100x12@2 100x12@2,100x12", 102.5)]
    [InlineData("100x12@2 100x12@2 100x12@2,100x12@0", 102.5)]
    [InlineData("40x12@2 40x12@2 40x12@2", 42.5)]
    [InlineData("50x12@2 50x12@2 50x12@2", 55)]
    public void Calculate_RaisesTwoStepsForABeginnerLowerBodyCompound_OnlyWhenTheLogsSupportIt(string history, double weightKg)
    {
        // Act
        var target = ProgressionCalculator.Calculate(Settings, State(history), BeginnerSquat);

        // Assert
        Assert.Equal((ProgressionReason.IncreaseWeight, (decimal)weightKg), (target.Reason, target.WeightKg!.Value));
    }

    [Fact]
    public void Calculate_RaisesOneStepOnly_AfterALighterSession()
    {
        // Arrange
        var state = State("100x12@2 100x12@2 100x12@2", ProgressionReason.ReducedVolume);

        // Act
        var target = ProgressionCalculator.Calculate(Settings, state, BeginnerSquat);

        // Assert
        Assert.Equal(102.5m, target.WeightKg);
    }

    [Theory]
    [InlineData(200, 105)]
    [InlineData(134, 102.5)]
    public void Calculate_RaisesTwoStepsEarly_OnlyWhenTheEstimateSupportsThem(int estimateKg, double weightKg)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m, 0, 2);
        var state = State("100x9@3") with
        {
            Estimate = new RollingEstimate(estimateKg, StrengthEstimateBasis.RirAdjusted, true),
            Confidence = StrengthConfidence.High,
        };

        // Act
        var target = ProgressionCalculator.Calculate(settings, state, BeginnerSquat);

        // Assert
        Assert.Equal((ProgressionReason.IncreaseWeight, (decimal)weightKg), (target.Reason, target.WeightKg!.Value));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void Calculate_KeepsAPersonalisedJumpWithinItsBounds(double stepKg)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, (decimal)stepKg);

        foreach (var weight in new[] { 2.5m, 20m, 61.3m, 140m })
        {
            foreach (var effort in new int?[] { null, 0, 1, 2, 3 })
            {
                var state = State(string.Join(' ', Enumerable.Repeat(
                    FormattableString.Invariant($"{weight}x12{(effort is null ? "" : $"@{effort}")}"), 5)));
                var standard = ProgressionCalculator.Calculate(settings, state);

                // Act
                var target = ProgressionCalculator.Calculate(settings, state, BeginnerSquat);

                // Assert
                Assert.Equal(standard.Reason == ProgressionReason.IncreaseWeight, target.Reason == ProgressionReason.IncreaseWeight);
                var extraKg = target.WeightKg!.Value - standard.WeightKg!.Value;
                Assert.Contains(extraKg, new[] { 0m, settings.WeightStepKg });
                Assert.True(extraKg == 0 || (effort >= 2 && target.WeightKg <= weight * 1.10m));
            }
        }
    }

    [Theory]
    [InlineData(4, ProgressionReason.AddRep)]
    [InlineData(5, ProgressionReason.Stalled)]
    public void Calculate_NeedsALongerFlatRun_ForALowerBodyCompound(int sessions, ProgressionReason reason)
    {
        // Arrange
        var state = State(string.Join(' ', Enumerable.Repeat("100x10@2", sessions)));
        var rules = Rules(TrainingLevel.Intermediate, BodyRegion.Lower, ExerciseMechanic.Compound);

        // Act
        var target = ProgressionCalculator.Calculate(Settings, state, rules);
        var trend = TrendSummarizer.Summarize(Settings, state, target.Reason, CoachStateSettings.Default, rules);

        // Assert
        Assert.Equal(reason, target.Reason);
        Assert.Equal(reason == ProgressionReason.Stalled, trend.Trend == StallTrend.Stalled);
    }

    [Theory]
    [InlineData("100x10@2 100x9@1 100x8@1", StallTrend.Stalled)]
    [InlineData("100x10@2 100x10@2 100x10@2 100x10@2", StallTrend.Flat)]
    [InlineData("100x10 100x10 100x10 100x10 100x10", StallTrend.Flat)]
    public void Detect_DelaysOnlyAFlatStall_ForALowerBodyCompound(string history, StallTrend trend)
    {
        // Arrange
        var rules = Rules(TrainingLevel.Intermediate, BodyRegion.Lower, ExerciseMechanic.Compound);

        // Act
        var summary = TrendSummarizer.Summarize(Settings, State(history), ProgressionReason.AddRep, CoachStateSettings.Default, rules);

        // Assert
        Assert.Equal(trend, summary.Trend);
    }

    [Theory]
    [InlineData(5, 3, false)]
    [InlineData(6, 2, true)]
    public void Apply_StartsTheLighterWeekOneSessionLater_ForALowerBodyCompound(int sessions, int sets, bool isReduced)
    {
        // Arrange
        var state = State(string.Join(' ', Enumerable.Repeat("100x10@2", sessions)));
        var rules = Rules(TrainingLevel.Intermediate, BodyRegion.Lower, ExerciseMechanic.Compound);
        var target = ProgressionCalculator.Calculate(Settings, state, rules);

        // Act
        var relief = StallResponseCalculator.Apply(Settings, 3, state, target, FirstDay.AddDays(sessions), rules);

        // Assert
        Assert.Equal(sets, relief.Sets);
        Assert.Equal(isReduced, relief.Target.Reason == ProgressionReason.ReducedVolume);
    }

    [Fact]
    public void Apply_ShrinksAKeptJumpToOneStep_WithLowReadiness()
    {
        // Arrange
        var state = State("100x12@2 100x12@2 100x12@2");
        var target = ProgressionCalculator.Calculate(Settings, state, BeginnerSquat);

        // Act
        var modified = TargetModifierCalculator.Apply(Settings, state, target, 1, FatigueContext.None, false, BeginnerSquat);

        // Assert
        Assert.Equal(105m, target.WeightKg);
        Assert.Equal((102.5m, ProgressionReason.IncreaseWeight), (modified.Target.WeightKg!.Value, modified.Target.Reason));
        Assert.Contains(TargetModifier.ReadinessKeptStep, modified.Modifiers);
    }

    private static ProgressionRules Rules(TrainingLevel level, BodyRegion region, ExerciseMechanic mechanic) =>
        ProgressionRules.Default.PersonalisedFor(level, new ExerciseClassProfile(region, mechanic));

    private static StrengthState State(string oldestFirst, ProgressionReason? latestServed = null)
    {
        var texts = oldestFirst.Split(' ');
        var sessions = texts
            .Select((text, index) => new ExerciseSession(
                FirstDay.AddDays(index),
                Sets(text),
                index == texts.Length - 1 ? latestServed : null))
            .ToList();

        return StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);
    }

    private static List<LoggedSet> Sets(string session)
    {
        var groups = session.Split(',');

        return groups.SelectMany(group =>
        {
            var parts = group.Split('x', '@');
            var set = new LoggedSet(
                int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
                decimal.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
                parts.Length > 2 ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : null);

            return Enumerable.Repeat(set, groups.Length > 1 && group == groups[^1] ? 1 : 3);
        }).ToList();
    }
}
