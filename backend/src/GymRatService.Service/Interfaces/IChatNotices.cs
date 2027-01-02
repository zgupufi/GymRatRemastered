namespace GymRatService.Service.Interfaces;

public interface IChatNotices
{
    string WorkoutsChanged { get; }

    string WorkoutsSaved(IReadOnlyList<string> names);

    string SuggestionsOnly { get; }

    string ReplyCutOff { get; }
}
