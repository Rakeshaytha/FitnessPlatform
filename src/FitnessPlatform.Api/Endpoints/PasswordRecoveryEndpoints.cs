using System.Net.Mail;
using System.Text;
using FitnessPlatform.Contracts.Authentication;
using FitnessPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace FitnessPlatform.Api.Endpoints;

internal static class PasswordRecoveryEndpoints
{
    internal const string RateLimitPolicy = "password-recovery";

    public static void MapPasswordRecovery(this RouteGroupBuilder group)
    {
        group.MapPost("/forgot-password", RequestAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        group.MapPost("/reset-password", ResetAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
    }

    private static async Task<IResult> RequestAsync(
        ForgotPasswordRequest request, UserManager<ApplicationUser> users,
        AccountEmail mail, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        if (email is not { Length: > 0 and <= 254 } || !MailAddress.TryCreate(email, out var address) ||
            !string.Equals(address.Address, email, StringComparison.Ordinal))
        {
            return Results.BadRequest(new { Error = "Enter a valid email address." });
        }

        var configured = await mail.SendLinkAsync(address, "reset-password", "Reset your RepPath password",
            "Use this link to reset your RepPath password", async () =>
            {
                var user = await users.FindByEmailAsync(email);
                return user is { IsActive: true } ? (user.Id, await users.GeneratePasswordResetTokenAsync(user)) : null;
            }, cancellationToken);

        if (!configured)
        {
            return Results.Json(new { Error = "Password recovery is temporarily unavailable." }, statusCode: 503);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> ResetAsync(ResetPasswordRequest request, UserManager<ApplicationUser> users)
    {
        if (request.UserId == Guid.Empty || request.Token is not { Length: > 0 and <= 2048 } ||
            request.Password is not { Length: > 0 and <= 256 })
        {
            return InvalidLink();
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
        }
        catch (FormatException)
        {
            return InvalidLink();
        }

        var user = await users.FindByIdAsync(request.UserId.ToString());
        if (user is not { IsActive: true }) return InvalidLink();

        var result = await users.ResetPasswordAsync(user, token, request.Password);
        if (result.Succeeded) return Results.NoContent();

        if (result.Errors.Any(error => !error.Code.StartsWith("Password", StringComparison.Ordinal))) return InvalidLink();

        return Results.BadRequest(new { Errors = result.Errors.Select(error => error.Description) });
    }

    private static IResult InvalidLink() =>
        Results.BadRequest(new { Error = "This reset link is invalid or expired. Request a new link." });
}
