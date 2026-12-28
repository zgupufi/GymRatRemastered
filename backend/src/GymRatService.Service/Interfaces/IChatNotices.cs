namespace GymRatService.Service.Interfaces;

public interface IChatNotices
{
    string WorkoutsChanged { get; }

    string SuggestionsOnly { get; }

    string ReplyCutOff { get; }
}
