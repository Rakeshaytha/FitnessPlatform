using Android.App;
using Android.Content.PM;
using Android.OS;

namespace FitnessPlatform.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // RepPath starts at sign-in after process recreation. Restoring the old
        // Android fragments would attach workout pages to the wrong MAUI window.
        base.OnCreate(null);
        if (Window is { } window)
        {
            var canvas = Android.Graphics.Color.ParseColor("#0B0D10");
            window.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(canvas));
            if (AndroidX.Core.View.WindowCompat.GetInsetsController(window, window.DecorView) is { } insets)
                insets.AppearanceLightStatusBars = false;
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
                window.SetStatusBarColor(canvas);
        }
    }
}
