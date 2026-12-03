using Android.App;
using Android.Content;
using Android.Content.PM;

namespace FitnessPlatform.Mobile;

[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = "reppath-auth", DataHost = "google")]
public sealed class GoogleCallbackActivity : Microsoft.Maui.Authentication.WebAuthenticatorCallbackActivity
{
}
