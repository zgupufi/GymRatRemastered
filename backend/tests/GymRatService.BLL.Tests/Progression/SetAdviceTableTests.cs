using System.Text.Json;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class SetAdviceTableTests
{
    private static readonly Table Shared = JsonSerializer.Deserialize<Table>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "setAdviceTable.json")),
        JsonSerializerOptions.Web)!;

    public static TheoryData<string> RuleIds => new(Shared.Rules.Select(rules => rules.Id));

    public static TheoryData<decimal> Steps => new(Shared.Cases.Select(item => item.Step).Distinct());

    [Theory]
    [MemberData(nameof(Steps))]
    public void Calculate_SizesTheLoadChangeTheWayTheSharedTableExpects(decimal step)
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, step), 3);

        Assert.Equal(
            (step * Shared.StepsPerAdjustment, step * Shared.LighterFromSteps),
            (plan.LoadChangeKg, plan.LighterFromWeightKg));
    }

    [Theory]
    [MemberData(nameof(RuleIds))]
    public void Calculate_SendsTheRulesTheSharedTableExpects(string id)
    {
        var rules = Shared.Rules.Single(item => item.Id == id);
        var settings = new ProgressionSettings(rules.RepsMin, rules.RepsMax, 2.5m, rules.RirMin, rules.RirMax);

        var plan = SetAdjustmentCalculator.Calculate(settings, 3, rules.AllowsHeavier, rules.Asked);

        Assert.Equal(rules.Triggers, plan.Triggers);
        Assert.Equal((rules.RepsMin, rules.TargetRepsToFailure), (plan.RepsMin, plan.TargetRepsToFailure));
        Assert.Equal(
            (Shared.EarlySetCount, Shared.MaximumFittedRepsToFailure, Shared.MaximumLoadDropFraction),
            (plan.EarlySetCount, plan.MaximumFittedRepsToFailure, plan.MaximumLoadDropFraction));
        Assert.Equal(
            (Shared.MaximumLoadRaiseFraction, Shared.MaximumSessionChangeFraction),
            (plan.MaximumLoadRaiseFraction, plan.MaximumSessionChangeFraction));
    }

    private sealed record Table(
        int EarlySetCount,
        int StepsPerAdjustment,
        int LighterFromSteps,
        int MaximumFittedRepsToFailure,
        decimal MaximumLoadDropFraction,
        decimal MaximumLoadRaiseFraction,
        decimal MaximumSessionChangeFraction,
        IReadOnlyList<Rules> Rules,
        IReadOnlyList<Case> Cases);

    private sealed record Case(decimal Step);

    private sealed record Rules(
        string Id,
        int RepsMin,
        int RepsMax,
        int RirMin,
        int RirMax,
        int Asked,
        bool AllowsHeavier,
        int TargetRepsToFailure,
        IReadOnlyList<SetAdjustmentTrigger> Triggers);
}
