namespace GymRatService.Repository.Search;

public sealed record ExerciseSearchQuery(IReadOnlyList<string> Words, string Canonical)
{
    public bool IsEmpty => Words.Count == 0;
}
