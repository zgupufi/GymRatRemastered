using Microsoft.Extensions.AI;
using ChatCompletionOptions = OpenAI.Chat.ChatCompletionOptions;

namespace GymRatService.API.Extensions;

public sealed class DataCollectionChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    private static readonly BinaryData Provider = BinaryData.FromString("{\"data_collection\":\"deny\"}");

    public override Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        options = options?.Clone() ?? new ChatOptions();
        options.RawRepresentationFactory = _ =>
        {
            var completion = new ChatCompletionOptions();
#pragma warning disable SCME0001
            completion.Patch.Set("$.provider"u8, Provider);
#pragma warning restore SCME0001

            return completion;
        };

        return base.GetResponseAsync(messages, options, cancellationToken);
    }
}
