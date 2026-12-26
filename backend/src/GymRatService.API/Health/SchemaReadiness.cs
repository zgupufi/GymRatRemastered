namespace GymRatService.API.Health;

public sealed class SchemaReadiness(string requiredChangeset)
{
    private volatile bool _confirmed;

    public string RequiredChangeset { get; } = requiredChangeset;

    public bool Confirmed => _confirmed;

    public void Confirm() => _confirmed = true;
}
