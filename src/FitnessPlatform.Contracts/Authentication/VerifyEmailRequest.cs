namespace FitnessPlatform.Contracts.Authentication;

public sealed record VerifyEmailRequest(Guid UserId, string? Token);
