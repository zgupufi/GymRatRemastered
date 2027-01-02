using GymRatService.Service.Usage;
using Microsoft.Extensions.AI;

namespace GymRatService.Service.Services;

public sealed class UsageTrackingChatClient(IChatClient inner, long tokenCeiling = long.MaxValue, Func<bool>? isOutOfToolTime = null) : DelegatingChatClient(inner)
{
    public long UsedTokens { get; private set; }

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var sent = messages.ToList();

        if (options?.Tools is { Count: > 0 } && (UsedTokens >= tokenCeiling || isOutOfToolTime?.Invoke() == true))
        {
            options = options.Clone();
            options.Tools = null;
        }

        try
        {
            var response = await base.GetResponseAsync(sent, options, cancellationToken);

            UsedTokens += response.Usage?.TotalTokenCount is > 0 and var reported
                ? reported
                : ChatTokenEstimator.EstimateInput(sent, options) + ChatTokenEstimator.EstimateOutput(response);

            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            UsedTokens += ChatTokenEstimator.EstimateInput(sent, options) + (options?.MaxOutputTokens ?? 0);

            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
    }
}
