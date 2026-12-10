namespace FitnessPlatform.Mobile;

public partial class MainPage : ContentPage
{
    internal const string MemberTokenKey = "reppath-member-token";
    internal static void ClearMemberSession()
    {
        SecureStorage.Default.Remove(MemberTokenKey);
        MemberPrivacyPage.ClearCachedExport();
#if ANDROID
        WorkoutReminderReceiver.Disable();
#endif
    }

    private static async Task StoreMemberSessionAsync(string token, bool remember)
    {
#if ANDROID
        var previous = await SecureStorage.Default.GetAsync(MemberTokenKey);
        if (previous is null || MemberTrainingApi.MemberStorageKey(previous, "reminder") != MemberTrainingApi.MemberStorageKey(token, "reminder"))
            WorkoutReminderReceiver.Disable();
#endif
        if (remember)
            await SecureStorage.Default.SetAsync(MemberTokenKey, token);
        else
            SecureStorage.Default.Remove(MemberTokenKey);
        Preferences.Default.Set(RememberSessionKey, remember);
    }

    private const string RememberSessionKey = "reppath-remember-session";
    private readonly MemberAuthApi auth = new();
    private bool triedSessionRestore;
    private bool signingIn;

    public MainPage()
    {
        InitializeComponent();
        RememberSession.IsChecked = Preferences.Default.Get(RememberSessionKey, false);
        FilledControl.RemoveUnderline(EmailEntry);
        FilledControl.RemoveUnderline(PasswordEntry);
        FilledControl.HighlightFocus(EmailEntry, EmailSurface);
        FilledControl.HighlightFocus(PasswordEntry, PasswordSurface);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (triedSessionRestore) return;
        triedSessionRestore = true;
        if (signingIn || !RememberSession.IsChecked) return;
        signingIn = true;
        SignInForm.IsEnabled = false;
        try
        {
            var token = await SecureStorage.Default.GetAsync(MemberTokenKey);
            if (string.IsNullOrEmpty(token)) return;
            SignInMessage.Text = "Restoring your session…";
            var api = new MemberTrainingApi(token);
            try
            {
                MemberTrainingApi.RequireWorkoutConnectivity();
                await api.GetAsync<FitnessPlatform.Contracts.Profiles.MemberAppSettings>("api/member/settings");
            }
            catch (HttpRequestException error) when (error.StatusCode is null && api.CanOpenOffline)
            {
                // A previously authenticated, unexpired remembered session can open its own cached plans.
            }
            if (Window?.Page == this) Window.Page = new MemberTabsPage(api);
        }
        catch (HttpRequestException error) when (error.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        {
            ClearMemberSession();
            SignInMessage.Text = "Your session expired. Sign in to continue.";
        }
        catch (Exception)
        {
            SignInMessage.Text = "Couldn’t restore your session. Sign in to continue.";
        }
        finally
        {
            signingIn = false;
            SignInForm.IsEnabled = true;
        }
    }

    private void OnRememberTapped(object? sender, TappedEventArgs e) => RememberSession.IsChecked = !RememberSession.IsChecked;

    private void OnEmailCompleted(object? sender, EventArgs e) => PasswordEntry.Focus();

    private void OnMessageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == Label.TextProperty.PropertyName && sender is Label label)
            SignInStatus.IsVisible = !string.IsNullOrWhiteSpace(label.Text);
    }

    private void OnPasswordVisibilityClicked(object? sender, EventArgs e)
    {
        if (!signingIn)
            SetPasswordVisibility(PasswordEntry.IsPassword);
    }

    protected override void OnDisappearing()
    {
        SetPasswordVisibility(false);
        base.OnDisappearing();
    }

    private void SetPasswordVisibility(bool show)
    {
        if (PasswordEntry.IsPassword == !show) return;
        var cursor = PasswordEntry.CursorPosition;
        PasswordEntry.IsPassword = !show;
        PasswordEntry.CursorPosition = Math.Min(cursor, PasswordEntry.Text?.Length ?? 0);
        PasswordToggle.Source = show ? "password_hide.png" : "password_show.png";
        SemanticProperties.SetDescription(PasswordToggle, show ? "Hide password" : "Show password");
    }

    private async void OnRegisterClicked(object? sender, EventArgs e) => await OpenAccountPageAsync(AccountAction.Register);
    private async void OnForgotClicked(object? sender, EventArgs e) => await OpenAccountPageAsync(AccountAction.ForgotPassword);
    private async void OnTrackDeletionClicked(object? sender, EventArgs e) => await Navigation.PushModalAsync(new AccountDeletionTrackingPage());
    private async void OnResendClicked(object? sender, EventArgs e) => await OpenAccountPageAsync(AccountAction.ResendVerification);

    private Task OpenAccountPageAsync(AccountAction action) =>
        signingIn ? Task.CompletedTask : Navigation.PushModalAsync(new AccountActionPage(action, EmailEntry.Text));

    private async void OnGoogleClicked(object? sender, EventArgs e)
    {
        if (signingIn) return;
        signingIn = true;
        SignInForm.IsEnabled = false;
        SignInMessage.Text = "Opening Google…";
        try
        {
            var login = await GoogleMemberSignIn.SignInAsync();
            await StoreMemberSessionAsync(login.AccessToken, RememberSession.IsChecked);
            PasswordEntry.Text = "";
            Window.Page = new MemberTabsPage(new MemberTrainingApi(login.AccessToken));
        }
        catch (InvalidOperationException error) { SignInMessage.Text = error.Message; }
        catch (OperationCanceledException) { SignInMessage.Text = "Google sign-in was cancelled or timed out."; }
        catch (Exception) { SignInMessage.Text = "Google sign-in could not be completed. Try again."; }
        finally { signingIn = false; SignInForm.IsEnabled = true; }
    }

    private async void OnSignInClicked(object? sender, EventArgs e)
    {
        if (signingIn) return;
        var email = EmailEntry.Text?.Trim(' ', '\t', '\r', '\n', '\u00A0', '\u200B', '\u200E', '\u200F', '\uFEFF');
        var password = PasswordEntry.Text;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            SignInMessage.Text = "Enter your email address and password.";
            return;
        }

        signingIn = true;
        SignInForm.IsEnabled = false;
        SignInMessage.Text = "Signing in…";
        try
        {
            var login = await auth.SignInAsync(email, password);
            await StoreMemberSessionAsync(login.AccessToken, RememberSession.IsChecked);
            PasswordEntry.Text = "";
            Window.Page = new MemberTabsPage(new MemberTrainingApi(login.AccessToken));
        }
        catch (InvalidOperationException problem) { SignInMessage.Text = problem.Message; }
        catch (Exception problem) when (problem is HttpRequestException or TaskCanceledException)
        { SignInMessage.Text = "Could not reach RepPath. Check that the development API is running."; }
        catch (Exception) { SignInMessage.Text = "Sign-in could not be completed. Try again."; }
        finally
        {
            signingIn = false;
            SignInForm.IsEnabled = true;
        }
    }
}
