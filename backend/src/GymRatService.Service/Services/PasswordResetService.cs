using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Extensions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Security;

namespace GymRatService.Service.Services;

public class PasswordResetService(
    IUsersRepository usersRepository,
    IPasswordResetTokensRepository passwordResetTokensRepository,
    IPasswordHasher passwordHasher,
    IRefreshTokenGenerator tokenGenerator,
    ILoginAttemptLimiter loginAttemptLimiter,
    TimeProvider timeProvider) : IPasswordResetService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(24);

    public async Task<string> CreateTokenAsync(string email, CancellationToken cancellationToken)
    {
        var user = await usersRepository.GetByEmailAsync(email.NormalizeEmail(), cancellationToken)
            ?? throw new BusinessLogicException(ErrorCodes.UserNotFound);

        var now = timeProvider.GetUtcNow();
        var generated = tokenGenerator.Generate();

        await passwordResetTokensRepository.AddAsync(
            new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = generated.Hash,
                CreatedAt = now,
                ExpiresAt = now + TokenLifetime,
            },
            cancellationToken);

        return generated.Token;
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var hashedPassword = passwordHasher.Hash(request.NewPassword);

        var userId = await passwordResetTokensRepository.TryResetPasswordAsync(
            tokenGenerator.Hash(request.Token),
            hashedPassword.Hash,
            hashedPassword.Salt,
            timeProvider.GetUtcNow(),
            cancellationToken);

        if (userId is null)
        {
            throw new BusinessLogicException(ErrorCodes.InvalidResetToken);
        }

        var user = await usersRepository.GetByIdAsync(userId.Value, cancellationToken);

        if (user is not null)
        {
            loginAttemptLimiter.Reset($"login:{user.Email.NormalizeEmail()}");
        }
    }
}
