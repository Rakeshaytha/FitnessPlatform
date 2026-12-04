using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;

namespace FitnessPlatform.Mobile;

[Activity(Name = "com.reppath.beta.HealthPermissionsActivity", Exported = true)]
[IntentFilter(new[] { "androidx.health.ACTION_SHOW_PERMISSIONS_RATIONALE" })]
public sealed class HealthPermissionsActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var text = new TextView(this)
        {
            Text = "RepPath reads workout type and time only when you choose to import workouts. It writes completed RepPath workouts when you choose to export them. Manage or remove access in Health Connect."
        };
        text.SetPadding(48, 48, 48, 48);
        SetContentView(text);
    }
}
