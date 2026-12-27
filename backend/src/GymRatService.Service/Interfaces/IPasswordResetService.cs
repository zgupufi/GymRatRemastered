using GymRatService.Common.DTOs.Auth;

namespace GymRatService.Service.Interfaces;

public interface IPasswordResetService
{
    Task<string> CreateTokenAsync(string email, CancellationToken cancellationToken);

    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken);
}
