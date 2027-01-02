using GymRatService.Service.Interfaces;
using Microsoft.Extensions.AI;

namespace GymRatService.Service.Services;

public sealed class AppLimitChatClient(IChatClient inner, IChatAppLimiter limiter) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        await limiter.ReserveCallAsync(cancellationToken);

        return await base.GetResponseAsync(messages, options, cancellationToken);
    }
}
