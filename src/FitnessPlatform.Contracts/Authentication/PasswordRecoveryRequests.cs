namespace FitnessPlatform.Contracts.Authentication;

public sealed record ForgotPasswordRequest(string? Email);
public sealed record ResetPasswordRequest(Guid UserId, string? Token, string? Password);
