using GymRatService.Common.Errors;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;

namespace GymRatService.API.Commands;

public static class CreateResetLinkCommand
{
    public const string Name = "create-reset-link";

    public static async Task<int> RunAsync(IServiceProvider services, string email, TextWriter output, TextWriter error)
    {
        var origin = services.GetRequiredService<IConfiguration>()["Cors:AllowedOrigins:0"];

        if (string.IsNullOrWhiteSpace(origin))
        {
            await error.WriteLineAsync("Cors:AllowedOrigins:0 is not set, so the link has no web address.");

            return 1;
        }

        await using var scope = services.CreateAsyncScope();

        try
        {
            var token = await scope.ServiceProvider
                .GetRequiredService<IPasswordResetService>()
                .CreateTokenAsync(email, CancellationToken.None);

            await output.WriteLineAsync($"{origin.TrimEnd('/')}/reset-password#token={token}");
            await output.WriteLineAsync("The link works once and for 24 hours.");

            return 0;
        }
        catch (BusinessLogicException exception) when (exception.Code == ErrorCodes.UserNotFound)
        {
            await error.WriteLineAsync("No account has this email address.");

            return 1;
        }
    }
}
