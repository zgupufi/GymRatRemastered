using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class StallResponseCalculatorTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private static readonly ProgressionSettings Settings = new(8, 12, 2.5m);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 3)]
    [InlineData(5, 3)]
    [InlineData(6, 4)]
    [InlineData(7, 5)]
    [InlineData(8, 5)]
    [InlineData(10, 7)]
    public void ReducedSets_RemovesAboutAThird_AndNeverGoesBelowOne(int planned, int expected)
    {
        // Act
        var sets = StallResponseCalculator.ReducedSets(planned, StallResponseSettings.Default);

        // Assert
        Assert.Equal(expected, sets);
    }

    [Fact]
    public void Apply_ChangesNothing_WithoutHistory()
    {
        // Act
        var plan = Apply(3, FirstDay);

        // Assert
        Assert.Equal((ProgressionReason.NoHistory, 3, (DateTimeOffset?)null), (plan.Target.Reason, plan.Sets, plan.EndsAt));
    }

    [Fact]
    public void Apply_ChangesNothing_OnASingleStalledReading()
    {
        // Arrange
        var history = Repeat(4, Flat());

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 3, (DateTimeOffset?)null), (plan.Target.Reason, plan.Sets, plan.EndsAt));
    }

    [Fact]
    public void Apply_CutsSetsForOneWeek_AfterTwoStalledReadingsInARow()
    {
        // Arrange
        var history = Repeat(5, Flat());

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((100m, 10, ProgressionReason.ReducedVolume), (plan.Target.WeightKg, plan.Target.Reps, plan.Target.Reason));
        Assert.Equal((2, (DateTimeOffset?)null), (plan.Sets, plan.EndsAt));
    }

    [Theory]
    [InlineData(6, 11, ProgressionReason.ReducedVolume, 2)]
    [InlineData(6, 12, ProgressionReason.Stalled, 3)]
    public void Apply_EndsTheLighterWeek_SixAndAHalfDaysAfterTheFirstSessionServedWithIt(
        int days, int hours, ProgressionReason reason, int sets)
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), Served(2)];

        // Act
        var plan = Apply(3, StartOf(5).AddDays(days).AddHours(hours), history);

        // Assert
        Assert.Equal((reason, sets), (plan.Target.Reason, plan.Sets));
    }

    [Theory]
    [InlineData(7 * 24 - 1)]
    [InlineData(7 * 24)]
    [InlineData(7 * 24 + 1)]
    [InlineData(8 * 24)]
    [InlineData(28 * 24 - 1)]
    public void Apply_StillOffersFewerSets_ToTheNextWeeklySession(int hoursAfterTheLatest)
    {
        // Arrange
        var history = Weekly(Repeat(5, Flat()));

        // Act
        var plan = Apply(3, StartOf(28).AddHours(hoursAfterTheLatest), history);

        // Assert
        Assert.Equal((ProgressionReason.ReducedVolume, 2, (DateTimeOffset?)null), (plan.Target.Reason, plan.Sets, plan.EndsAt));
    }

    [Fact]
    public void Apply_CountsALighterWeekThatWasDoneInFull_AsANormalSession()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), Served(3)];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.NotEqual(ProgressionReason.ReducedVolume, plan.Target.Reason);
        Assert.Equal(3, plan.Sets);
    }

    [Fact]
    public void Apply_RaisesTheTarget_AfterARecordInALighterWeekDoneInFull()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), new(Sets(100, 2, 12, 12, 12), ProgressionReason.ReducedVolume)];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((102.5m, 8, 3, ProgressionReason.IncreaseWeight), (plan.Target.WeightKg!.Value, plan.Target.Reps, plan.Sets, plan.Target.Reason));
    }

    [Fact]
    public void Apply_StartsNoNewLighterWeekFor28Days_AfterOneThatWasDoneInFull()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), Served(3), .. Repeat(4, Flat())];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.NotEqual(ProgressionReason.ReducedVolume, plan.Target.Reason);
    }

    [Theory]
    [InlineData(20, ProgressionReason.Stalled)]
    [InlineData(29, ProgressionReason.ReducedVolume)]
    public void Apply_PausesTheNextLighterWeek_ForTwentyEightDaysFromARefusedOne(int daysBack, ProgressionReason reason)
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), Served(3), .. Repeat(daysBack - 1, Flat())];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal(reason, plan.Target.Reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void Apply_GivesTheNormalTarget_OnTheSameWeekdayOfTheNextWeek_WhateverTheMinute(int minutesAfterTheStart)
    {
        // Arrange
        var started = 5 + 5 / 1440.0;
        SessionSpec[] history = [.. Repeat(5, Flat()), Served(2) with { Day = started }];

        // Act
        var plan = Apply(3, FirstDay.AddDays(started + 7).AddMinutes(minutesAfterTheStart - 5), history);

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 3, (DateTimeOffset?)null), (plan.Target.Reason, plan.Sets, plan.EndsAt));
    }

    [Fact]
    public void Apply_DropsALighterWeekThatNobodyStarted_AfterFourWeeks()
    {
        // Arrange
        var history = Repeat(5, Flat());

        // Act
        var plan = Apply(3, StartOf(4).AddDays(28), history);

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 3), (plan.Target.Reason, plan.Sets));
    }

    [Theory]
    [InlineData(-1, ProgressionReason.ReducedVolume)]
    [InlineData(0, ProgressionReason.Stalled)]
    [InlineData(1, ProgressionReason.Stalled)]
    public void Apply_CountsTheWeekFromTheServedSession_ForWeeklyTraining(int hoursFromSevenDays, ProgressionReason reason)
    {
        // Arrange
        var history = Weekly([.. Repeat(5, Flat()), Served(2)]);

        // Act
        var plan = Apply(3, StartOf(35).AddDays(6.5).AddHours(hoursFromSevenDays), history);

        // Assert
        Assert.Equal(reason, plan.Target.Reason);
    }

    [Fact]
    public void Apply_StartsANewWeek_WithoutReachingBackIntoAnEarlierOne()
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(5, Flat()),
            .. Repeat(6, Served(2)),
            .. Repeat(5, Flat()),
            Served(2),
        ];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((ProgressionReason.ReducedVolume, 2, StartOf(16).AddDays(6.5)), (plan.Target.Reason, plan.Sets, plan.EndsAt));
    }

    [Fact]
    public void Apply_ChangesNothing_WhenThereIsOnlyOnePlannedSet()
    {
        // Arrange
        var history = Repeat(5, Flat());

        // Act
        var plan = Apply(1, DayAfter(history), history);

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 1), (plan.Target.Reason, plan.Sets));
    }

    [Fact]
    public void Apply_KeepsTheLoadFromBeforeTheWeek_WhenALighterSessionWasEasy()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), new(Sets(95, 2, 12, 12), ProgressionReason.ReducedVolume)];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((100m, 10, ProgressionReason.ReducedVolume), (plan.Target.WeightKg, plan.Target.Reps, plan.Target.Reason));
        Assert.Equal((2, StartOf(5).AddDays(6.5)), (plan.Sets, plan.EndsAt));
    }

    [Fact]
    public void Apply_DoesNotRaiseTheTarget_AfterAFailedSessionInTheLighterWeek()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), new(Sets(100, 0, 6, 5), ProgressionReason.ReducedVolume)];
        var state = State(history);
        var held = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((ProgressionReason.ReducedVolume, 2, StartOf(5).AddDays(6.5)), (plan.Target.Reason, plan.Sets, plan.EndsAt));
        Assert.Equal((held.WeightKg, 8), (plan.Target.WeightKg, plan.Target.Reps));
        Assert.Equal(held.Details.Contains(TargetReasonDetail.LoadReduced), plan.Target.Details.Contains(TargetReasonDetail.LoadReduced));
    }

    [Fact]
    public void Apply_LetsTheLighterDayTakeOver_AfterTwoFailedSessionsInTheLighterWeek()
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(5, Flat()),
            .. Repeat(2, new SessionSpec(Sets(100, 0, 6, 5), ProgressionReason.ReducedVolume)),
        ];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal(ProgressionReason.ReducedLoadAndVolume, plan.Target.Reason);
        Assert.Equal(2, plan.Sets);
        Assert.True(plan.Target.WeightKg <= 97.5m);
    }

    [Fact]
    public void Apply_StaysAtTheLighterLoad_ForTheRestOfTheWeekAfterALighterDay()
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(5, Flat()),
            .. Repeat(2, new SessionSpec(Sets(100, 0, 6, 5), ProgressionReason.ReducedVolume)),
            new(Sets(95, 2, 9, 9), ProgressionReason.ReducedLoadAndVolume),
        ];
        var followUp = ProgressionCalculator.Calculate(Settings, State(history));

        // Act
        var plan = Apply(3, StartOf(8).AddHours(1), history);

        // Assert
        Assert.Equal((ProgressionReason.ReducedVolume, 2), (plan.Target.Reason, plan.Sets));
        Assert.Equal((followUp.WeightKg, followUp.Reps), (plan.Target.WeightKg, plan.Target.Reps));
    }

    [Fact]
    public void Apply_KeepsTheLighterWeek_WhenASessionInItWasServedAnotherTarget()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(5, Flat()), Served(2), new(Sets(100, 2, 10), ProgressionReason.AddRep)];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((ProgressionReason.ReducedVolume, 2, StartOf(5).AddDays(6.5)), (plan.Target.Reason, plan.Sets, plan.EndsAt));
    }

    [Fact]
    public void Apply_DoesNotAskForMoreRepsThanAHold_BeforeTheLighterWeekStarts()
    {
        // Arrange
        var history = Repeat(5, new SessionSpec([new(10, 100, 2), new(6, 90, 0)]));
        var held = ProgressionCalculator.Calculate(Settings, State(history));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((100m, 8), (held.WeightKg, held.Reps));
        Assert.Equal((ProgressionReason.ReducedVolume, 2, (DateTimeOffset?)null), (plan.Target.Reason, plan.Sets, plan.EndsAt));
        Assert.Equal((100m, 8), (plan.Target.WeightKg, plan.Target.Reps));
    }

    [Theory]
    [InlineData(105.23, 100.23)]
    [InlineData(100.24, 95.24)]
    [InlineData(101.5, 96.5)]
    [InlineData(100, 95)]
    public void Apply_DropsAtLeastHalfAStep_OffTheWeightGrid(double lastKg, double expectedKg)
    {
        // Arrange
        var history = Repeat(2, new SessionSpec(Sets((decimal)lastKg, null, 6, 5, 5)));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((decimal)expectedKg, plan.Target.WeightKg);
    }

    [Theory]
    [InlineData(0, 7, ProgressionReason.Stalled)]
    [InlineData(1, 7, ProgressionReason.Stalled)]
    [InlineData(2, 7, ProgressionReason.Stalled)]
    [InlineData(3, 7, ProgressionReason.Stalled)]
    [InlineData(3, 29, ProgressionReason.ReducedVolume)]
    public void Apply_WaitsForThreeNormalSessionsAndFourWeeks_BeforeAnotherLighterWeek(int normalSessions, int daysAfterTheLighterWeek, ProgressionReason reason)
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(5, Flat()),
            new(Sets(100, 2, 10, 10), ProgressionReason.ReducedVolume),
            .. Repeat(normalSessions, Flat()),
        ];
        var now = StartOf(5).AddDays(daysAfterTheLighterWeek);

        // Act
        var plan = Apply(3, now, history);

        // Assert
        Assert.Equal(reason, plan.Target.Reason);
        Assert.Equal(reason == ProgressionReason.ReducedVolume ? 2 : 3, plan.Sets);
    }

    [Theory]
    [InlineData(new[] { 11, 11, 11, 8, 8, 9 }, false)]
    [InlineData(new[] { 11, 11, 11, 8, 8, 9, 9 }, false)]
    [InlineData(new[] { 11, 11, 11, 8, 8, 9, 9, 9 }, true)]
    public void Apply_DoesNotCutSets_WhileAClimbBackIsStillRising(int[] reps, bool isRelieved)
    {
        // Arrange
        var history = reps.Select(count => new SessionSpec(Sets(100, 2, count, count, count))).ToArray();

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal(isRelieved, plan.Target.Reason == ProgressionReason.ReducedVolume);
        Assert.Equal(isRelieved ? 2 : 3, plan.Sets);
    }

    [Fact]
    public void Apply_CutsLoadAndSetsForTheNextSession_AfterRepeatedLimitSetsTwiceInARow()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(4, Strong()), .. Repeat(2, Collapse())];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((97.5m, 8, ProgressionReason.ReducedLoadAndVolume), (plan.Target.WeightKg, plan.Target.Reps, plan.Target.Reason));
        Assert.Equal((2, (DateTimeOffset?)null), (plan.Sets, plan.EndsAt));
        Assert.Single(plan.Target.Details, TargetReasonDetail.LoadReduced);
    }

    [Fact]
    public void Apply_StillCutsLoadAndSets_WhenTheNextSessionComesWeeksLater()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(4, Strong()), .. Repeat(2, Collapse())];

        // Act
        var plan = Apply(3, FirstDay.AddDays(200), history);

        // Assert
        Assert.Equal(ProgressionReason.ReducedLoadAndVolume, plan.Target.Reason);
    }

    [Fact]
    public void Apply_EndsTheLighterDay_AfterOneSessionServedWithIt()
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(4, Strong()),
            .. Repeat(2, Collapse()),
            new(Sets(97.5m, 0, 8, 8), ProgressionReason.ReducedLoadAndVolume),
        ];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.NotEqual(ProgressionReason.ReducedLoadAndVolume, plan.Target.Reason);
        Assert.Equal(3, plan.Sets);
    }

    [Fact]
    public void Apply_ChangesNothing_AfterOneStrugglingSession()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(4, Strong()), Collapse()];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((ProgressionReason.Hold, 3), (plan.Target.Reason, plan.Sets));
    }

    [Fact]
    public void Apply_ChangesNothing_WhenEachSessionHasOnlyOneLimitSet()
    {
        // Arrange
        var history = Repeat(3, new SessionSpec([new(10, 100, 2), new(10, 100, 2), new(10, 100, 0)]));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal(3, plan.Sets);
        Assert.NotEqual(ProgressionReason.ReducedLoadAndVolume, plan.Target.Reason);
    }

    [Fact]
    public void Apply_ChangesNothing_WhenTheTwoStrugglesWereAtDifferentWeights()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(4, Strong()), Collapse(), new(Sets(102.5m, 0, 6, 5, 5))];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal(3, plan.Sets);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(6, true)]
    public void Apply_CountsOnlyMissedReps_WhenTheEffortZoneAllowsFailure(int reps, bool isRelieved)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m, 0, 2);
        var history = Repeat(2, new SessionSpec(Sets(100, 0, reps, reps, reps)));

        // Act
        var plan = Apply(settings, 3, DayAfter(history), history);

        // Assert
        Assert.Equal(isRelieved, plan.Target.Reason == ProgressionReason.ReducedLoadAndVolume);
    }

    [Fact]
    public void Apply_StepsTheLoadDown_WhenNoEffortWasLogged()
    {
        // Arrange
        var history = Repeat(2, new SessionSpec(Sets(100, null, 6, 5, 5)));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((95m, 8, ProgressionReason.ReducedLoadAndVolume), (plan.Target.WeightKg, plan.Target.Reps, plan.Target.Reason));
        Assert.Contains(TargetReasonDetail.LoadReduced, plan.Target.Details);
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    [InlineData(14, true)]
    public void Apply_NamesAFlatRunWithoutRatings_AfterSixSessions_AndChangesNothingElse(int sessions, bool named)
    {
        // Arrange
        var history = Repeat(sessions, new SessionSpec(Sets(60, null, 10, 10, 10)));
        var state = State(history).WithPlannedSets(3);
        var normal = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal(named, plan.Target.Details.Contains(TargetReasonDetail.FlatWithoutEffort));
        Assert.Equal((normal.WeightKg, normal.Reps, normal.Reason), (plan.Target.WeightKg, plan.Target.Reps, plan.Target.Reason));
        Assert.Equal(3, plan.Sets);
    }

    [Fact]
    public void Apply_DropsTheFlatRunName_WhenTheLatestSessionHadOneMoreRep()
    {
        // Arrange
        SessionSpec[] history = [.. Repeat(6, new SessionSpec(Sets(60, null, 10, 10, 10))), new SessionSpec(Sets(60, null, 11, 11, 11))];

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.DoesNotContain(TargetReasonDetail.FlatWithoutEffort, plan.Target.Details);
    }

    [Fact]
    public void Apply_DoesNotNameAFlatRun_ForARaiseOrForSetsRatedEasy()
    {
        // Arrange
        var rated = Repeat(8, new SessionSpec(Sets(60, 3, 12, 12, 12)));
        var raise = Repeat(8, new SessionSpec(Sets(60, null, 12, 12, 12)));

        // Act
        var ratedPlan = Apply(3, DayAfter(rated), rated);
        var raisePlan = Apply(3, DayAfter(raise), raise);

        // Assert
        Assert.DoesNotContain(TargetReasonDetail.FlatWithoutEffort, ratedPlan.Target.Details);
        Assert.Equal(ProgressionReason.IncreaseWeight, raisePlan.Target.Reason);
        Assert.DoesNotContain(TargetReasonDetail.FlatWithoutEffort, raisePlan.Target.Details);
    }

    [Fact]
    public void Apply_DoesNotNameAFlatRun_WhenTheSetsWereRated()
    {
        // Arrange
        var history = Repeat(8, new SessionSpec(Sets(60, 2, 10, 10, 10)));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.DoesNotContain(TargetReasonDetail.FlatWithoutEffort, plan.Target.Details);
    }

    [Fact]
    public void Apply_CutsOnlySets_ForBodyweight()
    {
        // Arrange
        var history = Repeat(2, new SessionSpec(Sets(0, 0, 8, 8, 6)));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((0m, 8, ProgressionReason.ReducedLoadAndVolume), (plan.Target.WeightKg, plan.Target.Reps, plan.Target.Reason));
        Assert.Equal(2, plan.Sets);
        Assert.DoesNotContain(TargetReasonDetail.LoadReduced, plan.Target.Details);
    }

    [Theory]
    [InlineData(3, 2, ProgressionReason.ReducedLoadAndVolume)]
    [InlineData(1, 1, ProgressionReason.Hold)]
    public void Apply_CutsOnlySets_WhenOneStepIsTooLargeADrop(int planned, int sets, ProgressionReason reason)
    {
        // Arrange
        var history = Repeat(2, new SessionSpec(Sets(5, 0, 8, 8, 8)));

        // Act
        var plan = Apply(planned, DayAfter(history), history);

        // Assert
        Assert.Equal((5m, reason, sets), (plan.Target.WeightKg, plan.Target.Reason, plan.Sets));
    }

    [Fact]
    public void Apply_CutsOnlyTheLoad_WhenThereIsOnePlannedSet()
    {
        // Arrange
        var history = Repeat(2, Collapse());

        // Act
        var plan = Apply(1, DayAfter(history), history);

        // Assert
        Assert.Equal((97.5m, 1, ProgressionReason.ReducedLoadAndVolume), (plan.Target.WeightKg, plan.Sets, plan.Target.Reason));
    }

    [Fact]
    public void Calculate_LeavesLighterSessionsOutOfTheStallTrend()
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(4, Flat()),
            new(Sets(80, 1, 8, 8), ProgressionReason.ReducedLoadAndVolume),
            new(Sets(80, 1, 7, 7), ProgressionReason.ReducedVolume),
            Flat(),
        ];

        // Act
        var target = ProgressionCalculator.Calculate(Settings, State(history));

        // Assert
        Assert.Equal(ProgressionReason.Stalled, target.Reason);
    }

    private static SessionSpec Flat() => new(Sets(100, 2, 10, 10, 10));

    private static SessionSpec Strong() => new(Sets(100, 2, 9, 9, 9));

    private static SessionSpec Collapse() => new(Sets(100, 0, 6, 5, 5));

    private static SessionSpec Served(int sets) =>
        new(Sets(100, 2, Enumerable.Repeat(10, sets).ToArray()), ProgressionReason.ReducedVolume);

    private static SessionSpec[] Weekly(SessionSpec[] history) =>
        history.Select((session, index) => session with { Day = index * 7 }).ToArray();

    private static SessionSpec[] Repeat(int count, SessionSpec session) => Enumerable.Repeat(session, count).ToArray();

    private static LoggedSet[] Sets(decimal weightKg, int? repsInReserve, params int[] reps) =>
        reps.Select(count => new LoggedSet(count, weightKg, repsInReserve)).ToArray();

    private static DateTimeOffset StartOf(int index) => FirstDay.AddDays(index);

    private static DateTimeOffset DayAfter(SessionSpec[] history) => StartOf(history.Length);

    private static StrengthState State(SessionSpec[] history) => StrengthStateCalculator.Calculate(
        history
            .Select((session, index) => new ExerciseSession(
                FirstDay.AddDays(session.Day ?? index), session.Sets, session.ServedReason))
            .ToList(),
        StrengthStateSettings.Default);

    [Theory]
    [InlineData(new[] { 0 })]
    [InlineData(new[] { 0, 3 })]
    [InlineData(new[] { 0, 2, 4 })]
    [InlineData(new[] { 0, 1, 3, 4 })]
    [InlineData(new[] { 0, 1, 2, 3, 4 })]
    [InlineData(new[] { 0, 1, 2, 3, 4, 5, 6 })]
    public void Replay_LeavesFourWeeksBetweenLighterWeeks_AndStillReachesTheDeloadOffer(int[] weekdays)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);
        var rules = ProgressionRules.Default;
        var firstDay = new DateTimeOffset(2026, 1, 5, 18, 0, 0, TimeSpan.Zero);
        static LoggedSet[] Sets(int count) => [.. Enumerable.Repeat(new LoggedSet(10, 100, 2), count)];
        List<ExerciseSession> history = [new(firstDay, Sets(3), ProgressionReason.NoHistory)];
        List<int> lighterDays = [];
        var offers = 0;

        // Act
        foreach (var day in Enumerable.Range(0, 16).SelectMany(week => weekdays.Select(weekday => (week * 7) + weekday)).Skip(1))
        {
            var now = firstDay.AddDays(day);
            var state = StrengthStateCalculator.Calculate(history, StrengthStateSettings.Default);
            var normal = ProgressionCalculator.Calculate(settings, state, rules);
            var plan = StallResponseCalculator.Apply(settings, 3, state, normal, now, rules);
            offers += DeloadCalculator.Offer(settings, state, normal, null, now, null, rules, false) is null ? 0 : 1;
            if (plan.Target.Reason == ProgressionReason.ReducedVolume)
            {
                lighterDays.Add(day);
            }

            history.Add(new(now, Sets(plan.Sets), plan.Target.Reason));
        }

        // Assert
        var starts = lighterDays.Aggregate(new List<int>(), (found, day) => found.Count == 0 || day >= found[^1] + 7 ? [.. found, day] : found);
        Assert.All(starts.Zip(starts.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 28, int.MaxValue));
        Assert.InRange(lighterDays.Count, 1, history.Count / 4);
        Assert.NotEqual(0, offers);
    }

    [Fact]
    public void Apply_DoesNotStartALighterDay_WhenTheLifterGetsStrongerAtFailure()
    {
        // Arrange
        var history = Repeat(2, new SessionSpec(Sets(60, 0, 13, 13, 12)));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.NotEqual(ProgressionReason.ReducedLoadAndVolume, plan.Target.Reason);
        Assert.Equal((62.5m, 3), (plan.Target.WeightKg, plan.Sets));
    }

    [Fact]
    public void Apply_DoesNotStartALighterDay_WhenOnlyTheLastSetGoesToFailureTwice()
    {
        // Arrange
        var history = Repeat(2, new SessionSpec([new(12, 60, 2), new(12, 60, 2), new(14, 60, 0)]));

        // Act
        var plan = Apply(3, DayAfter(history), history);

        // Assert
        Assert.Equal((ProgressionReason.IncreaseWeight, 3), (plan.Target.Reason, plan.Sets));
    }

    [Fact]
    public void State_KeepsTheNewestEightNormalSessionsAndTheLighterOnesBetweenThem()
    {
        // Arrange
        SessionSpec[] history =
        [
            .. Repeat(10, Flat()),
            .. Repeat(3, new SessionSpec(Sets(100, 2, 10, 10), ProgressionReason.ReducedVolume)),
            .. Repeat(2, Flat()),
        ];
        var plain = Repeat(15, Flat());

        // Act
        var state = State(history);
        var plainState = State(plain);

        // Assert
        Assert.Equal(8, state.PointsOldestFirst.Count);
        Assert.Equal(11, state.TrendPointsOldestFirst.Count);
        Assert.Equal(3, state.TrendPointsOldestFirst.Count(point => point.IsRelief));
        Assert.Equal(8, plainState.TrendPointsOldestFirst.Count);
    }

    [Theory]
    [InlineData(-30, ProgressionReason.ReducedVolume)]
    [InlineData(-20, ProgressionReason.Stalled)]
    [InlineData(0, ProgressionReason.Stalled)]
    public void Apply_WaitsFourWeeksAfterTheStartOfADeload_BeforeALighterWeek(int deloadStartedDaysBefore, ProgressionReason reason)
    {
        // Arrange
        var history = Repeat(5, Flat());
        var restartsAt = StartOf(0).AddDays(deloadStartedDaysBefore);
        var state = StrengthStateCalculator.Calculate(
            history.Select((session, index) => new ExerciseSession(StartOf(index), session.Sets, session.ServedReason)).ToList(),
            StrengthStateSettings.Default,
            restartsAt);

        // Act
        var plan = StallResponseCalculator.Apply(Settings, 3, state, ProgressionCalculator.Calculate(Settings, state), DayAfter(history));

        // Assert
        Assert.Equal(reason, plan.Target.Reason);
    }

    private static ReliefPlan Apply(int plannedSets, DateTimeOffset now, params SessionSpec[] history) =>
        Apply(Settings, plannedSets, now, history);

    private static ReliefPlan Apply(ProgressionSettings settings, int plannedSets, DateTimeOffset now, SessionSpec[] history)
    {
        var state = State(history).WithPlannedSets(plannedSets);

        return StallResponseCalculator.Apply(settings, plannedSets, state, ProgressionCalculator.Calculate(settings, state), now);
    }

    private sealed record SessionSpec(LoggedSet[] Sets, ProgressionReason? ServedReason = null, double? Day = null);
}
