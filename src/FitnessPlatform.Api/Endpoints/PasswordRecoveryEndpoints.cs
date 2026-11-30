using System.Net;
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
        IConfiguration configuration, IWebHostEnvironment environment,
        ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        if (email is not { Length: > 0 and <= 254 } || !MailAddress.TryCreate(email, out var address) ||
            !string.Equals(address.Address, email, StringComparison.Ordinal))
        {
            return Results.BadRequest(new { Error = "Enter a valid email address." });
        }

        var settings = configuration.GetSection("PasswordRecovery");
        var pickup = environment.IsDevelopment() ? settings["PickupDirectory"] : null;
        var host = settings["SmtpHost"];
        if (!Uri.TryCreate(settings["WebBaseUrl"], UriKind.Absolute, out var webBase) ||
            (webBase.Scheme != "https" && !(environment.IsDevelopment() && webBase.IsLoopback && webBase.Scheme == "http")) ||
            !MailAddress.TryCreate(settings["FromAddress"], out var from) ||
            (string.IsNullOrWhiteSpace(pickup) && string.IsNullOrWhiteSpace(host)))
        {
            return Results.Json(new { Error = "Password recovery is temporarily unavailable." }, statusCode: 503);
        }

        var user = await users.FindByEmailAsync(email);
        if (user is { IsActive: true })
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var url = new Uri(webBase.AbsoluteUri.TrimEnd('/') + "/reset-password");
            var link = QueryHelpers.AddQueryString(url.AbsoluteUri, new Dictionary<string, string?>
            {
                ["userId"] = user.Id.ToString(),
                ["token"] = encoded
            });

            try
            {
                using var message = new MailMessage(from, address)
                {
                    Subject = "Reset your RepPath password",
                    BodyEncoding = Encoding.UTF8,
                    BodyTransferEncoding = System.Net.Mime.TransferEncoding.Base64,
                    Body = $"Use this link to reset your RepPath password:\n{link}\n\nIf you did not request this, you can ignore this email."
                };
                using var smtp = new SmtpClient();
                if (!string.IsNullOrWhiteSpace(pickup))
                {
                    smtp.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
                    smtp.PickupDirectoryLocation = Directory.CreateDirectory(Path.GetFullPath(pickup)).FullName;
                }
                else
                {
                    smtp.Host = host!;
                    smtp.Port = settings.GetValue<int?>("SmtpPort") ?? 587;
                    smtp.EnableSsl = true;
                    if (settings["SmtpUsername"] is { Length: > 0 } username)
                    {
                        smtp.Credentials = new NetworkCredential(username, settings["SmtpPassword"]);
                    }
                }

                await smtp.SendMailAsync(message, cancellationToken);
            }
            catch (Exception exception) when (exception is SmtpException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                loggerFactory.CreateLogger("PasswordRecovery").LogWarning(
                    "Password reset delivery failed ({ErrorType}).", exception.GetType().Name);
            }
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
