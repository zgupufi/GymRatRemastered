using GymRatService.Service.Interfaces;
using Microsoft.Extensions.Localization;

namespace GymRatService.API.Middleware;

public sealed class ChatNotices(IStringLocalizer<BusinessLogicExceptionMiddleware> localizer) : IChatNotices
{
    public string WorkoutsChanged => localizer["Chat_WorkoutsChanged"];

    public string WorkoutsSaved(IReadOnlyList<string> names) => localizer["Chat_WorkoutsSaved", string.Join(", ", names)];

    public string SuggestionsOnly => localizer["Chat_SuggestionsOnly"];

    public string ReplyCutOff => localizer["Chat_ReplyCutOff"];
}
