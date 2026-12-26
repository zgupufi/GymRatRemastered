using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface IPasswordResetTokensRepository
{
    Task AddAsync(PasswordResetToken token, CancellationToken cancellationToken);

    Task<Guid?> TryResetPasswordAsync(string tokenHash, string passwordHash, string passwordSalt, DateTimeOffset now, CancellationToken cancellationToken);
}
