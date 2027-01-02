using GymRatService.Repository;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Security;
using GymRatService.Service.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GymRatService.Service;

public static class ServiceLayerExtensions
{
    public static IServiceCollection AddServiceLayer(this IServiceCollection services, string? connectionString)
    {
        services.AddLocalization(options => options.ResourcesPath = "Resources");

        services.AddRepositoryLayer(connectionString);

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<IRefreshTokenGenerator, RefreshTokenGenerator>();
        services.AddScoped<IChatUsageLimiter, ChatUsageLimiter>();
        services.AddScoped<IChatAppLimiter, ChatAppLimiter>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ILoginAttemptLimiter, LoginAttemptLimiter>();
        services.AddSingleton<IDeletedAccountRegistry, DeletedAccountRegistry>();

        services.AddScoped<IExercisesService, ExercisesService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<IUsersService, UsersService>();
        services.AddScoped<IExportService, ExportService>();
        services.AddScoped<IWorkoutsService, WorkoutsService>();
        services.AddScoped<ISplitService, SplitService>();
        services.AddScoped<IAbandonedSessionsService, AbandonedSessionsService>();
        services.AddScoped<ISessionsService, SessionsService>();
        services.AddScoped<ISessionRatingsService, SessionRatingsService>();
        services.AddScoped<IDeloadsService, DeloadsService>();
        services.AddScoped<ITrainingLoadService, TrainingLoadService>();
        services.AddScoped<ICoachService, CoachService>();
        services.AddScoped<IChatService, ChatService>();

        return services;
    }
}
