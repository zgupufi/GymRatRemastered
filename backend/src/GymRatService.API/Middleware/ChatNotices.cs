using GymRatService.Service.Interfaces;
using Microsoft.Extensions.Localization;

namespace GymRatService.API.Middleware;

public sealed class ChatNotices(IStringLocalizer<BusinessLogicExceptionMiddleware> localizer) : IChatNotices
{
    public string WorkoutsChanged => localizer["Chat_WorkoutsChanged"];

    public string SuggestionsOnly => localizer["Chat_SuggestionsOnly"];

    public string ReplyCutOff => localizer["Chat_ReplyCutOff"];
}
