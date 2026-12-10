using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class ExerciseCategoryIcon : Image
{
    internal ExerciseCategoryIcon(string category)
    {
        Source = $"{ExerciseCategoryAnatomy.IconName(category)}.png";
        HeightRequest = 62;
        WidthRequest = 62;
        HorizontalOptions = LayoutOptions.Center;
        Aspect = Aspect.AspectFit;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
    }
}
