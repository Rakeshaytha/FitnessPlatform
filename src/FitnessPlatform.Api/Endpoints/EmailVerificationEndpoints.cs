using System.Net.Mail;
using System.Text;
using FitnessPlatform.Contracts.Authentication;
using FitnessPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace FitnessPlatform.Api.Endpoints;

internal static class EmailVerificationEndpoints
{
    internal static void MapEmailVerification(this RouteGroupBuilder group)
    {
        group.MapPost("/resend-verification", ResendAsync).AllowAnonymous()
            .RequireRateLimiting(PasswordRecoveryEndpoints.RateLimitPolicy);
        group.MapPost("/verify-email", VerifyAsync).AllowAnonymous()
            .RequireRateLimiting(PasswordRecoveryEndpoints.RateLimitPolicy);
    }

    private static Task<IResult> ResendAsync(ForgotPasswordRequest request, UserManager<ApplicationUser> users,
        AccountEmail mail, CancellationToken cancellationToken) =>
        SendAsync(request.Email?.Trim(), users, mail, cancellationToken);

    internal static async Task<IResult> SendAsync(string? email, UserManager<ApplicationUser> users,
        AccountEmail mail, CancellationToken cancellationToken)
    {
        if (email is not { Length: > 0 and <= 254 } || !MailAddress.TryCreate(email, out var address) ||
            !string.Equals(address.Address, email, StringComparison.Ordinal))
        {
            return Results.BadRequest(new { Error = "Enter a valid email address." });
        }

        var configured = await mail.SendLinkAsync(address, "verify-email", "Verify your RepPath email",
            "Use this link to verify your RepPath email", async () =>
            {
                var user = await users.FindByEmailAsync(email);
                return user is { IsActive: true, EmailConfirmed: false } && await users.IsInRoleAsync(user, "Member")
                    ? (user.Id, await users.GenerateEmailConfirmationTokenAsync(user)) : null;
            }, cancellationToken);

        return configured ? Results.NoContent() : Results.Json(
            new { Error = "Verification email is temporarily unavailable." }, statusCode: 503);
    }

    private static async Task<IResult> VerifyAsync(VerifyEmailRequest request, UserManager<ApplicationUser> users)
    {
        if (request.UserId == Guid.Empty || request.Token is not { Length: > 0 and <= 2048 }) return InvalidLink();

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
        if (user is not { IsActive: true } || !await users.IsInRoleAsync(user, "Member")) return InvalidLink();

        var result = await users.ConfirmEmailAsync(user, token);
        return result.Succeeded ? Results.NoContent() : InvalidLink();
    }

    private static IResult InvalidLink() =>
        Results.BadRequest(new { Error = "This verification link is invalid or expired. Request a new link." });
}
