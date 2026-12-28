namespace GymRatService.API.Health;

public sealed class SchemaReadiness(params string[] requiredChangesets)
{
    private volatile bool _confirmed;

    public IReadOnlyList<string> RequiredChangesets { get; } = requiredChangesets.Distinct().ToArray();

    public bool Confirmed => _confirmed;

    public void Confirm() => _confirmed = true;
}
