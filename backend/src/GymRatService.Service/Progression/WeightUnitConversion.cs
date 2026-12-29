using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class WeightUnitConversion
{
    private const int KilogramStepDecimals = 4;

    public static decimal FromKilograms(decimal weightKg, WeightUnit unit)
    {
        if (unit != WeightUnit.Pounds)
        {
            return weightKg;
        }

        var displayStep = WeightStepSettings.Default.PoundDisplayStep;

        return Math.Round(weightKg * WeightStepSettings.PoundsPerKilogram / displayStep, MidpointRounding.AwayFromZero) * displayStep;
    }

    public static decimal ToKilograms(decimal step, WeightUnit unit) =>
        unit == WeightUnit.Pounds ? Math.Round(step / WeightStepSettings.PoundsPerKilogram, KilogramStepDecimals) : step;

    public static string Symbol(WeightUnit unit) => unit == WeightUnit.Pounds ? "lb" : "kg";
}
