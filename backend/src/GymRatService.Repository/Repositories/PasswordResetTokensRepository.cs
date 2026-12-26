using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository.Repositories;

public class PasswordResetTokensRepository(GymRatDbContext context) : IPasswordResetTokensRepository
{
    public async Task AddAsync(PasswordResetToken token, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.PasswordResetTokens
            .Where(existing => existing.UserId == token.UserId && existing.UsedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(existing => existing.UsedAt, token.CreatedAt), cancellationToken);

        context.PasswordResetTokens.Add(token);

        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<Guid?> TryResetPasswordAsync(string tokenHash, string passwordHash, string passwordSalt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var claimed = await context.PasswordResetTokens
            .Where(token => token.TokenHash == tokenHash && token.UsedAt == null && token.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.UsedAt, now), cancellationToken);

        if (claimed == 0)
        {
            return null;
        }

        var userId = await context.PasswordResetTokens
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => token.UserId)
            .SingleAsync(cancellationToken);

        await context.Users
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.PasswordHash, passwordHash)
                    .SetProperty(user => user.PasswordSalt, passwordSalt),
                cancellationToken);

        await context.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);

        await context.PasswordResetTokens
            .Where(token => token.UserId == userId && token.UsedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.UsedAt, now), cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return userId;
    }
}
