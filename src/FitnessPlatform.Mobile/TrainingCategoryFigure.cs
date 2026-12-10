namespace FitnessPlatform.Mobile;

internal sealed class TrainingCategoryFigure : Image
{
    private const string FeaturedAnimation = "FeaturedCategoryMotion";

    internal TrainingCategoryFigure(string category, string? workoutType, double height, bool featured)
    {
        var name = Illustration(category) ?? Illustration(workoutType) ?? "strength";
        Source = $"discover_{name}.png";
        Aspect = Aspect.AspectFit;
        HeightRequest = height;
        WidthRequest = height;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
        if (featured) Loaded += (_, _) => Start();
        Unloaded += (_, _) => Stop();
    }

    internal void Start()
    {
        if (!MotionEnabled()) return;
        this.AbortAnimation(FeaturedAnimation);
        new Animation(progress =>
        {
            var motion = Math.Sin(progress * 2 * Math.PI);
            TranslationY = -3 * motion;
            Scale = 1 + .035 * motion;
        }).Commit(this, FeaturedAnimation, length: 1300, easing: Easing.SinInOut,
            finished: (_, _) => { TranslationY = 0; Scale = 1; });
    }

    internal void Stop()
    {
        this.AbortAnimation(FeaturedAnimation);
        TranslationY = 0;
        Scale = 1;
    }

    private static bool MotionEnabled()
    {
#if ANDROID
        return global::Android.Animation.ValueAnimator.AreAnimatorsEnabled();
#elif IOS
        return !UIKit.UIAccessibility.IsReduceMotionEnabled;
#else
        return false;
#endif
    }

    private static string? Illustration(string? category) => category?.Trim().ToLowerInvariant() switch
    {
        "home" or "home training" => "home",
        "gym" or "gym training" => "gym",
        "endurance" or "endurance training" => "endurance",
        "powerlifting" => "powerlifting",
        "outdoor" or "outdoors" or "outdoor training" or "outdoors training" => "outdoor",
        "cardio" => "cardio",
        "mobility" or "mobility & rehab" => "mobility",
        "strength" or "strength & hypertrophy" => "strength",
        _ => null
    };
}
