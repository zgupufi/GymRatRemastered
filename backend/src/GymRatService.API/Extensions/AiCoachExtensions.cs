using System.ClientModel;
using System.ClientModel.Primitives;
using GymRatService.API.Middleware;
using GymRatService.Common.Settings;
using GymRatService.Service.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

namespace GymRatService.API.Extensions;

public static class AiCoachExtensions
{
    public static IServiceCollection AddAiCoach(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AiCoachSettings>(configuration.GetSection(AiCoachSettings.SectionName));

        services.AddScoped<IChatNotices, ChatNotices>();

        services.AddSingleton<IChatClient>(serviceProvider =>
            CreateChatClient(serviceProvider.GetRequiredService<IOptions<AiCoachSettings>>().Value));

        return services;
    }

    private static IChatClient CreateChatClient(AiCoachSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            return new UnconfiguredChatClient();
        }

        var client = new OpenAIClient(
            new ApiKeyCredential(settings.ApiKey),
            new OpenAIClientOptions
            {
                Endpoint = new Uri(settings.Endpoint),
                NetworkTimeout = TimeSpan.FromSeconds(settings.RequestTimeoutSeconds),
                RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
            });

        var chatClient = client.GetChatClient(settings.Model).AsIChatClient();

        return settings.DenyDataCollection ? new DataCollectionChatClient(chatClient) : chatClient;
    }
}
