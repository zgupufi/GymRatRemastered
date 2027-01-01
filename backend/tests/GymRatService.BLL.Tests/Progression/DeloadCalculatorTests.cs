using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class DeloadCalculatorTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private static readonly ProgressionSettings Settings = new(8, 12, 2.5m);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 2)]
    [InlineData(5, 3)]
    [InlineData(6, 3)]
    [InlineData(10, 5)]
    public void ReducedSets_KeepsHalfRoundedUp(int planned, int expected)
    {
        // Act
        var sets = DeloadCalculator.ReducedSets(planned, DeloadSettings.Default);

        // Assert
        Assert.Equal(expected, sets);
    }

    [Theory]
    [InlineData(100, 2.5, 90)]
    [InlineData(62.5, 2.5, 57.5)]
    [InlineData(20, 2, 18)]
    [InlineData(10, 2, 8)]
    [InlineData(30, 5, 25)]
    [InlineData(5, 2, 5)]
    [InlineData(101.2, 2.5, 91.2)]
    public void Plan_CutsTheLoadModestly_OnTheStepGrid(double lastKg, double stepKg, double expectedKg)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, (decimal)stepKg);
        var history = Repeat(3, new SessionSpec(Sets((decimal)lastKg, 2, 10, 10, 10)));

        // Act
        var plan = Plan(settings, 3, history);

        // Assert
        Assert.Equal((decimal)expectedKg, plan.Target.WeightKg);
    }

    [Theory]
    [InlineData(100, 12, 8)]
    [InlineData(100, 10, 8)]
    [InlineData(100, 9, 7)]
    [InlineData(100, 8, 6)]
    [InlineData(100, 2, 1)]
    [InlineData(0, 20, 15)]
    [InlineData(0, 8, 6)]
    [InlineData(0, 2, 1)]
    [InlineData(0, 1, 1)]
    public void Plan_CutsReps_AndNeverGoesBelowOne(int weightKg, int lastReps, int expected)
    {
        // Arrange
        var history = Repeat(3, new SessionSpec(Sets(weightKg, 2, lastReps, lastReps, lastReps)));

        // Act
        var plan = Plan(Settings, 3, history);

        // Assert
        Assert.Equal(expected, plan.Target.Reps);
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(1, 3, 2)]
    [InlineData(2, 3, 3)]
    [InlineData(3, 3, 3)]
    public void Plan_RaisesTheTargetEffortZone_WithinTheScale(int rirMin, int rirMax, int expectedMinimum)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m, rirMin, rirMax);

        // Act
        var plan = Plan(settings, 3, Repeat(3, Flat()));

        // Assert
        Assert.Equal((expectedMinimum, 3), (plan.Settings.RirMin, plan.Settings.RirMax));
    }

    [Fact]
    public void Plan_MarksTheTargetAsADeloadWithALighterLoad()
    {
        // Act
        var plan = Plan(Settings, 4, Repeat(3, Flat()));

        // Assert
        Assert.Equal((ProgressionReason.Deload, 2, 100m), (plan.Target.Reason, plan.Sets, plan.Target.LastWeightKg));
        Assert.Equal([TargetReasonDetail.LoadReduced], plan.Target.Details);
    }

    [Theory]
    [InlineData(12, 10, 9)]
    [InlineData(5, 3, 3)]
    public void Plan_KeepsTheBodyweightDeloadAtOrBelowTheHeldReps(int reps, int heldReps, int deloadReps)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);
        var history = Repeat(3, new SessionSpec(Sets(0, 0, reps, reps, reps)));
        var state = State(history);
        var target = ProgressionCalculator.Calculate(settings, state);

        // Act
        var plan = DeloadCalculator.Plan(settings, 3, state, target);

        // Assert
        Assert.Equal(heldReps, target.Reps);
        Assert.Equal(deloadReps, plan!.Target.Reps);
        Assert.True(plan.Target.Reps <= target.Reps);
    }

    [Fact]
    public void Plan_ReturnsNothing_WithoutHistory()
    {
        // Arrange
        var state = State([]);

        // Act
        var plan = DeloadCalculator.Plan(Settings, 3, state, ProgressionCalculator.Calculate(Settings, state));

        // Assert
        Assert.Null(plan);
    }

    [Fact]
    public void Plan_StartsFromTheLastNormalSession_WhenALighterDayFollowed()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(3, Flat()), new(Sets(95, 2, 8, 8), ProgressionReason.ReducedLoadAndVolume)];

        // Act
        var plan = Plan(Settings, 3, history);

        // Assert
        Assert.Equal(90m, plan.Target.WeightKg);
    }

    [Fact]
    public void Plan_NeverAsksForMoreThanTheNormalTarget()
    {
        // Arrange
        var random = new Random(9);

        for (var run = 0; run < 3000; run++)
        {
            var history = Enumerable
                .Range(0, random.Next(1, 9))
                .Select(_ =>
                {
                    var weightKg = random.Next(0, 5) == 0 ? 0 : random.Next(1, 60) * 2.5m;
                    int? repsInReserve = random.Next(0, 5) is var effort && effort == 4 ? null : effort;
                    var sets = Enumerable
                        .Range(0, random.Next(1, 5))
                        .Select(_ => new LoggedSet(random.Next(1, 20), weightKg, repsInReserve))
                        .ToArray();

                    return new SessionSpec(sets);
                })
                .ToArray();
            var state = State(history);
            var normal = ProgressionCalculator.Calculate(Settings, state);

            // Act
            var plan = DeloadCalculator.Plan(Settings, 4, state, normal);

            // Assert
            Assert.NotNull(plan);
            Assert.True(plan.Target.WeightKg <= normal.WeightKg, $"Run {run}: weight {plan.Target.WeightKg} over {normal.WeightKg}");
            Assert.True(plan.Target.Reps <= normal.Reps, $"Run {run}: reps {plan.Target.Reps} over {normal.Reps}");
            Assert.InRange(plan.Target.Reps, 1, normal.Reps);
            Assert.Equal(2, plan.Sets);
        }
    }

    [Fact]
    public void Offer_SuggestsADeload_AfterTwoDeclinesAtHighEffort()
    {
        // Act
        var offer = Offer(Declines());

        // Assert
        Assert.Equal(DeloadTrigger.RepeatedDeclines, offer);
    }

    [Fact]
    public void Offer_SuggestsADeload_WhenTheStallOutlastsALighterWeek()
    {
        // Act
        var offer = Offer(StallAfterRelief());

        // Assert
        Assert.Equal(DeloadTrigger.StallAfterRelief, offer);
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public void Offer_SuggestsADeload_WhenTheStallOutlastsALighterWeekThatWasDoneInFull(int sessionsAfter, bool offered)
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), new(Sets(100, 2, 10, 10, 10), ProgressionReason.ReducedVolume), .. Repeat(sessionsAfter, Flat())];
        var state = State(history).WithPlannedSets(3);

        // Act
        var offer = DeloadCalculator.Offer(Settings, state, ProgressionCalculator.Calculate(Settings, state), null, StartOf(history, history.Length));

        // Assert
        Assert.Equal(offered ? DeloadTrigger.StallAfterRelief : null, offer);
    }

    [Theory]
    [InlineData(1, 4, null)]
    [InlineData(1, 5, DeloadTrigger.StallAfterRelief)]
    [InlineData(1, 7, DeloadTrigger.StallAfterRelief)]
    [InlineData(3, 7, null)]
    public void Offer_SuggestsADeload_ForALastingStallWhenThePlannedSetsCannotBeCut(int plannedSets, int sessions, DeloadTrigger? expected)
    {
        // Arrange
        var history = Repeat(sessions, new SessionSpec(Sets(100, 2, 10)));
        var state = State(history);
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var offer = DeloadCalculator.Offer(Settings, state, target, null, StartOf(history, history.Length), null, ProgressionRules.Default, plannedSets: plannedSets);

        // Assert
        Assert.Equal(expected, offer);
    }

    [Theory]
    [InlineData(3, DeloadTrigger.RepeatedDeclines)]
    [InlineData(21, DeloadTrigger.RepeatedDeclines)]
    [InlineData(28, null)]
    [InlineData(60, null)]
    public void Offer_ReadsTheFirstSessionsAfterALongBreakAsAFreshStart(int gapDays, DeloadTrigger? expected)
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(4, Flat()),
            new(Sets(100, 1, 9, 9, 9), Day: 3 + gapDays),
            new(Sets(100, 1, 8, 8, 8), Day: 4 + gapDays),
        ];

        // Act
        var offer = Offer(history);

        // Assert
        Assert.Equal(expected, offer);
    }

    [Fact]
    public void Offer_SuggestsNothing_ForAStallThatNoLighterSessionHasMet()
    {
        // Act
        var offer = Offer(Repeat(7, Flat()));

        // Assert
        Assert.Null(offer);
    }

    [Fact]
    public void Offer_WaitsForANormalSessionAfterTheLighterOne()
    {
        // Act
        var offer = Offer([.. Repeat(5, Flat()), Served()]);

        // Assert
        Assert.Null(offer);
    }

    [Fact]
    public void Offer_SuggestsNothing_WhileTheLifterProgresses()
    {
        // Act
        var offer = Offer([.. Repeat(5, Flat()), Served(), new(Sets(100, 2, 11, 11, 11))]);

        // Assert
        Assert.Null(offer);
    }

    [Theory]
    [InlineData(105, 10, 105, 10)]
    [InlineData(100, 11, 100, 11)]
    [InlineData(100, 12, 102.5, 9)]
    public void Offer_SuggestsNothing_ForANewStallAfterTheLighterWeekWorked(
        double firstKg, int firstReps, double laterKg, int laterReps)
    {
        // Arrange
        var progressed = new SessionSpec(Sets((decimal)firstKg, 2, firstReps, firstReps, firstReps));
        var stalledAgain = new SessionSpec(Sets((decimal)laterKg, 2, laterReps, laterReps, laterReps));

        for (var repeats = 1; repeats <= 5; repeats++)
        {
            foreach (var daysApart in new[] { 1, 3, 7 })
            {
                SessionSpec[] history = [.. Repeat(5, Flat()), Served(), progressed, .. Repeat(repeats, stalledAgain)];
                var spaced = history.Select((spec, index) => spec with { Day = index * daysApart }).ToArray();

                // Act
                var offer = Offer(spaced);

                // Assert
                Assert.Null(offer);
            }
        }
    }

    [Fact]
    public void Offer_SuggestsNothing_WhenTrainingImprovedAfterALighterDay()
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(2, new SessionSpec(Sets(100, 0, 6, 5, 5))),
            new(Sets(97.5m, 2, 8, 8), ProgressionReason.ReducedLoadAndVolume),
            .. Repeat(5, Flat()),
        ];

        // Act
        var offer = Offer(history);

        // Assert
        Assert.Null(offer);
    }

    [Theory]
    [InlineData(6, 95, 8, 97.5, 10)]
    [InlineData(7, 92.5, 8, 95, 11)]
    public void Offer_SuggestsNothing_WhenALighterLoadWithManyMoreRepsShowsMoreStrengthAfterALighterDay(
        int struggleReps, double lighterKg, int lighterReps, double laterKg, int laterReps)
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(2, new SessionSpec(Sets(100, 0, struggleReps, struggleReps, struggleReps))),
            new(Sets((decimal)lighterKg, 2, lighterReps, lighterReps), ProgressionReason.ReducedLoadAndVolume),
            .. Repeat(5, new SessionSpec(Sets((decimal)laterKg, 2, laterReps, laterReps, laterReps))),
        ];

        foreach (var daysApart in new[] { 3, 7 })
        {
            var spaced = history.Select((spec, index) => spec with { Day = index * daysApart }).ToArray();

            // Act
            var offer = Offer(spaced);

            // Assert
            Assert.Null(offer);
        }
    }

    [Fact]
    public void Offer_SuggestsADeload_WhenASecondLighterWeekAlsoFails()
    {
        // Arrange
        var heavier = new SessionSpec(Sets(105, 2, 10, 10, 10));
        SessionSpec[] history =
        [
            .. Repeat(5, Flat()), Served(),
            .. Repeat(4, heavier), new(Sets(105, 2, 10, 10), ProgressionReason.ReducedVolume),
            heavier,
        ];

        // Act
        var offer = Offer(history);

        // Assert
        Assert.Equal(DeloadTrigger.StallAfterRelief, offer);
    }

    [Fact]
    public void Offer_SuggestsNothing_WhenNoTrainingBeforeTheLighterSessionIsLeftToCompare()
    {
        // Act
        var offer = Offer([Served(), .. Repeat(6, Flat())]);

        // Assert
        Assert.Null(offer);
    }

    [Fact]
    public void Offer_SuggestsNothing_WithoutHistory()
    {
        // Act
        var offer = Offer([]);

        // Assert
        Assert.Null(offer);
    }

    [Theory]
    [InlineData(28 * 24 - 1, true)]
    [InlineData(28 * 24, false)]
    public void Offer_Expires_WhenTheLatestSessionIsOld(int hoursLater, bool isOffered)
    {
        // Arrange
        var history = Declines();

        // Act
        var offer = Offer(history, StartOf(history, history.Length - 1).AddHours(hoursLater));

        // Assert
        Assert.Equal(isOffered, offer is not null);
    }

    [Theory]
    [InlineData(1, 2, 30, false)]
    [InlineData(1, 3, 20, false)]
    [InlineData(1, 3, 21, true)]
    [InlineData(7, 3, 22, true)]
    [InlineData(7, 2, 40, false)]
    public void Offer_StaysQuietAfterADecline_UntilBothTheTimeAndTheSessionsHavePassed(
        int daysApart, int sessionsSince, int daysSince, bool isOffered)
    {
        // Arrange
        var declines = Declines();
        var history = declines.Select((spec, index) => spec with { Day = index * daysApart }).ToArray();
        var declinedAt = StartOf(history, history.Length - sessionsSince).AddHours(-1);

        // Act
        var offer = Offer(history, declinedAt.AddDays(daysSince), declinedAt);

        // Assert
        Assert.Equal(isOffered, offer is not null);
    }

    [Fact]
    public void ADeload_RestartsTheStallTrend_SoNothingFiresOnOlderSessions()
    {
        // Arrange
        SessionSpec[] history = [.. StallAfterRelief(), Flat()];
        var state = State(history, StartOf(history, history.Length - 1));
        var target = ProgressionCalculator.Calculate(Settings, state);
        var now = StartOf(history, history.Length);

        // Act
        var offer = DeloadCalculator.Offer(Settings, state, target, null, now);
        var relief = StallResponseCalculator.Apply(Settings, 3, state, target, now);

        // Assert
        Assert.Null(offer);
        Assert.Equal((ProgressionReason.AddRep, 3), (relief.Target.Reason, relief.Sets));
    }

    [Fact]
    public void ADeload_HidesStrugglingSessionsBeforeItFromTheStallResponses()
    {
        // Arrange
        var history = Repeat(3, new SessionSpec(Sets(100, 0, 6, 5, 5)));
        var state = State(history, StartOf(history, history.Length));
        var now = StartOf(history, history.Length + 1);

        // Act
        var relief = StallResponseCalculator.Apply(Settings, 3, state, ProgressionCalculator.Calculate(Settings, state), now);

        // Assert
        Assert.Equal(3, relief.Sets);
    }

    [Fact]
    public void ReliefReasons_IncludeTheDeload()
    {
        // Assert
        Assert.True(ReliefReasons.Contains(ProgressionReason.Deload));
    }

    [Fact]
    public void Offer_OffersADeloadForRepeatedJointAche_EvenWhileTheLoadIsStillProgressing()
    {
        // Arrange
        var history = Repeat(3, new SessionSpec(Sets(100, 2, 12, 12, 12)));
        var state = State(history);
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var withoutAche = DeloadCalculator.Offer(Settings, state, target, null, StartOf(history, 3));
        var withAche = DeloadCalculator.Offer(Settings, state, target, null, StartOf(history, 3), hasRepeatedJointAche: true);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Null(withoutAche);
        Assert.Equal(DeloadTrigger.JointAche, withAche);
    }

    [Fact]
    public void Offer_PrefersTheJointAcheTrigger_OverAStall()
    {
        var history = StallAfterRelief();
        var state = State(history);
        var target = ProgressionCalculator.Calculate(Settings, state);

        Assert.Equal(DeloadTrigger.JointAche, DeloadCalculator.Offer(Settings, state, target, null, StartOf(history, history.Length), hasRepeatedJointAche: true));
    }

    [Fact]
    public void Offer_OffersNothingForJointAche_WithoutHistory()
    {
        var state = State([]);
        var target = ProgressionCalculator.Calculate(Settings, state);

        Assert.Null(DeloadCalculator.Offer(Settings, state, target, null, FirstDay, hasRepeatedJointAche: true));
    }

    [Fact]
    public void Offer_OffersNothingForJointAche_AfterTheAcheOfferWasDeclinedRecently()
    {
        var history = Repeat(3, Flat());
        var state = State(history);
        var target = ProgressionCalculator.Calculate(Settings, state);
        var now = StartOf(history, 3);

        Assert.Null(DeloadCalculator.Offer(Settings, state, target, now.AddDays(-1), now, hasRepeatedJointAche: true, acheDeclinedAt: now.AddDays(-1)));
    }

    [Fact]
    public void Offer_OffersTheJointAcheDeload_AfterAPlateauDeloadWasDeclined()
    {
        // Arrange
        var history = Repeat(3, Flat());
        var state = State(history);
        var target = ProgressionCalculator.Calculate(Settings, state);
        var now = StartOf(history, 3);

        // Act
        var offer = DeloadCalculator.Offer(Settings, state, target, now.AddDays(-1), now, hasRepeatedJointAche: true);

        // Assert
        Assert.Equal(DeloadTrigger.JointAche, offer);
    }

    [Fact]
    public void Offer_OffersTheJointAcheDeload_WhenTheLatestSessionWasALighterOne()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(3, Flat()), Served()];
        var state = State(history);
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var offer = DeloadCalculator.Offer(Settings, state, target, null, StartOf(history, history.Length), hasRepeatedJointAche: true);

        // Assert
        Assert.Equal(DeloadTrigger.JointAche, offer);
    }

    [Fact]
    public void Offer_OffersNothingForJointAche_OnceTheOfferHasLapsed()
    {
        var history = Repeat(3, Flat());
        var state = State(history);
        var target = ProgressionCalculator.Calculate(Settings, state);

        Assert.Null(DeloadCalculator.Offer(Settings, state, target, null, StartOf(history, 3).AddDays(60), hasRepeatedJointAche: true));
    }

    [Theory]
    [InlineData("60x10@1,60x10@1,60x9@1,60x9@1", false)]
    [InlineData("60x10@1,60x10@1,60x9@1,60x8@1", true)]
    [InlineData("60x10@1,60x10@1,60x8@0,60x8@0", true)]
    [InlineData("60x10@1,60x10@1,60x8@1,60x8@1", true)]
    [InlineData("60x10@1,60x10@1,60x10@0,60x10@0", false)]
    [InlineData("60x10@1,60x10@1,60x9@0,60x9@0", true)]
    public void Offer_NeedsAMeaningfulDecline_NotOneRepFewer(string sessions, bool offers)
    {
        // Arrange
        var history = sessions.Split(',')
            .Select(text =>
            {
                var parts = text.Split('x', '@');

                return new SessionSpec(Sets(decimal.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture), Enumerable.Repeat(int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), 3).ToArray()));
            })
            .ToArray();

        // Act
        var trigger = Offer(history);

        // Assert
        Assert.Equal(offers, trigger == DeloadTrigger.RepeatedDeclines);
    }

    private static SessionSpec Flat() => new(Sets(100, 2, 10, 10, 10));

    private static SessionSpec Served() => new(Sets(100, 2, 10, 10), ProgressionReason.ReducedVolume);

    private static SessionSpec[] Declines() =>
        [.. Repeat(4, Flat()), new(Sets(100, 1, 9, 9, 9)), new(Sets(100, 1, 8, 8, 8))];

    private static SessionSpec[] StallAfterRelief() => [.. Repeat(5, Flat()), Served(), Flat()];

    private static SessionSpec[] Repeat(int count, SessionSpec session) => Enumerable.Repeat(session, count).ToArray();

    private static LoggedSet[] Sets(decimal weightKg, int? repsInReserve, params int[] reps) =>
        reps.Select(count => new LoggedSet(count, weightKg, repsInReserve)).ToArray();

    private static DateTimeOffset StartOf(SessionSpec[] history, int index) =>
        FirstDay.AddDays(index < history.Length ? history[index].Day ?? index : (history.LastOrDefault()?.Day ?? index - 1) + 1);

    private static StrengthState State(SessionSpec[] history, DateTimeOffset? trendRestartsAt = null) => StrengthStateCalculator.Calculate(
        history.Select((spec, index) => new ExerciseSession(StartOf(history, index), spec.Sets, spec.ServedReason)).ToList(),
        StrengthStateSettings.Default,
        trendRestartsAt);

    private static DeloadTrigger? Offer(SessionSpec[] history, DateTimeOffset? now = null, DateTimeOffset? declinedAt = null)
    {
        var state = State(history);

        return DeloadCalculator.Offer(
            Settings, state, ProgressionCalculator.Calculate(Settings, state), declinedAt, now ?? StartOf(history, history.Length));
    }

    private static DeloadPlan Plan(ProgressionSettings settings, int plannedSets, SessionSpec[] history)
    {
        var state = State(history);
        var plan = DeloadCalculator.Plan(settings, plannedSets, state, ProgressionCalculator.Calculate(settings, state));

        Assert.NotNull(plan);

        return plan;
    }

    private sealed record SessionSpec(LoggedSet[] Sets, ProgressionReason? ServedReason = null, double? Day = null);
}
