using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using FitnessPlatform.Contracts.Authentication;

namespace FitnessPlatform.Mobile;

internal sealed class AccountActionPage : MemberContentPage
{
    private readonly Entry email = new() { Placeholder = "Email address", Keyboard = Keyboard.Email };
    private readonly Entry password = new() { Placeholder = "Password", IsPassword = true };
    private readonly Entry confirm = new() { Placeholder = "Confirm password", IsPassword = true };
    private readonly AccountAction action;

    public AccountActionPage(AccountAction action, string? emailAddress)
        : base(action switch
        {
            AccountAction.Register => "Create member account",
            AccountAction.ResendVerification => "Resend verification email",
            _ => "Reset password"
        })
    {
        this.action = action;
        email.Text = emailAddress;
        Body.Add(email);
        if (action == AccountAction.Register)
        {
            Body.Add(password);
            Body.Add(confirm);
        }

        Body.Add(TextAction(action == AccountAction.Register ? "Create account" : "Send email", SubmitAsync));
        Body.Add(TextAction("Back to sign in", () => Navigation.PopModalAsync()));
        AddResults();
    }

    private Task SubmitAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (RepPathApi.Client.BaseAddress is null)
        {
            Results.Add(Text("The account server is not configured."));
            return;
        }
        var address = email.Text?.Trim() ?? "";
        if (!MailAddress.TryCreate(address, out var parsed) ||
            !string.Equals(parsed.Address, address, StringComparison.OrdinalIgnoreCase))
        {
            Results.Add(Text("Enter a valid email address."));
            return;
        }

        if (action == AccountAction.Register)
        {
            if (string.IsNullOrEmpty(password.Text) || password.Text != confirm.Text)
            {
                Results.Add(Text("Enter matching passwords."));
                return;
            }
            using var registration = await RepPathApi.Client.PostAsJsonAsync("api/auth/register", new RegisterRequest
            {
                Email = address, Password = password.Text, ConfirmPassword = confirm.Text
            });
            if (registration.StatusCode == HttpStatusCode.BadRequest || registration.StatusCode == HttpStatusCode.Conflict)
            {
                Results.Add(Text("Registration could not be completed. Check the password requirements or use sign-in if you already have an account."));
                return;
            }
            registration.EnsureSuccessStatusCode();
            var result = await registration.Content.ReadFromJsonAsync<RegisterResponse>();
            password.Text = confirm.Text = "";
            Results.Add(Text(result?.RequiresEmailVerification == true
                ? "Open the verification link in your email, then return to sign in."
                : "Account created. Return to sign in."));
            return;
        }

        var endpoint = action == AccountAction.ResendVerification ? "resend-verification" : "forgot-password";
        using var response = await RepPathApi.Client.PostAsJsonAsync($"api/auth/{endpoint}", new ForgotPasswordRequest(address));
        response.EnsureSuccessStatusCode();
        Results.Add(Text("If the account is eligible, you’ll receive an email. Open the link, then return to sign in."));
    }, "The request could not be completed. Try again later.");
}

internal enum AccountAction
{
    Register,
    ForgotPassword,
    ResendVerification
}
