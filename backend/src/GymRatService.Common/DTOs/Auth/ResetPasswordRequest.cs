namespace GymRatService.Common.DTOs.Auth;

public sealed record ResetPasswordRequest(string Token, string NewPassword);
