using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace FitnessPlatform.Api.Endpoints;

internal sealed class AccountEmail(IConfiguration configuration, IWebHostEnvironment environment, ILoggerFactory loggerFactory)
{
    internal bool VerificationRequired => configuration.GetValue<bool>("EmailVerification:Required");

    internal async Task<bool> SendLinkAsync(
        MailAddress address, string path, string subject, string prompt,
        Func<Task<(Guid UserId, string Token)?>> getToken, CancellationToken cancellationToken)
    {
        var settings = configuration.GetSection("PasswordRecovery");
        var pickup = environment.IsDevelopment() ? settings["PickupDirectory"] : null;
        var host = settings["SmtpHost"];
        if (!Uri.TryCreate(settings["WebBaseUrl"], UriKind.Absolute, out var webBase) ||
            (webBase.Scheme != "https" && !(environment.IsDevelopment() && webBase.IsLoopback && webBase.Scheme == "http")) ||
            !MailAddress.TryCreate(settings["FromAddress"], out var from) ||
            (string.IsNullOrWhiteSpace(pickup) && string.IsNullOrWhiteSpace(host)))
        {
            return false;
        }

        if (await getToken() is not { } account) return true;

        var url = webBase.AbsoluteUri.TrimEnd('/') + "/" + path;
        var link = QueryHelpers.AddQueryString(url, new Dictionary<string, string?>
        {
            ["userId"] = account.UserId.ToString(),
            ["token"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(account.Token))
        });

        using var message = new MailMessage(from, address)
        {
            Subject = subject,
            BodyEncoding = Encoding.UTF8,
            BodyTransferEncoding = System.Net.Mime.TransferEncoding.Base64,
            Body = $"{prompt}:\n{link}\n\nIf you did not request this, you can ignore this email."
        };
        await DeliverAsync(message, cancellationToken);
        return true;
    }

    internal async Task<bool> SendTrainerRequestAsync(MailAddress trainer, MailAddress member, string goal, CancellationToken ct)
    {
        if (!MailAddress.TryCreate(configuration["PasswordRecovery:FromAddress"], out var from))
            return false;

        using var message = new MailMessage(from, trainer)
        {
            Subject = "RepPath tailored workout plan request",
            Body = $"A RepPath member requested a tailored workout plan. Reply to contact them.\n\n{goal}"
        };
        message.ReplyToList.Add(member);
        return await DeliverAsync(message, ct);
    }

    private async Task<bool> DeliverAsync(MailMessage message, CancellationToken cancellationToken)
    {
        var settings = configuration.GetSection("PasswordRecovery");
        var pickup = environment.IsDevelopment() ? settings["PickupDirectory"] : null;
        var host = settings["SmtpHost"];
        if (string.IsNullOrWhiteSpace(pickup) && string.IsNullOrWhiteSpace(host))
            return false;

        try
        {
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
            return true;
        }
        catch (Exception exception) when (exception is SmtpException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            loggerFactory.CreateLogger("AccountEmail").LogWarning(
                "Email delivery failed ({ErrorType}).", exception.GetType().Name);
            return false;
        }
    }
}
