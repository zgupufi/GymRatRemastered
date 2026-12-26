namespace GymRatService.Repository.Search;

public sealed record ExerciseSearchQuery(IReadOnlyList<string> Words, string Canonical, bool HasText = false)
{
    public bool IsEmpty => Words.Count == 0;
}
