using System.Net;
using System.Text.Json;

namespace FitnessPlatform.Mobile;

internal abstract class MemberContentPage : ContentPage
{
    private readonly Label status = new();
    private bool busy;
    protected VerticalStackLayout Body { get; } = new() { Padding = 20, Spacing = 12 };
    protected VerticalStackLayout Results { get; } = new() { Spacing = 12 };

    protected MemberContentPage(string title, bool useScroll = true)
    {
        Title = title;
        Body.Add(Heading(title, 26));
        if (useScroll)
            Content = new ScrollView { Content = Body };
    }

    protected void AddResults()
    {
        Body.Add(status);
        Body.Add(Results);
    }

    protected async Task RunAsync(Func<Task> action, string failure)
    {
        if (busy)
            return;

        busy = true;
        Body.IsEnabled = false;
        status.Text = "Working…";
        try
        {
            await action();
            status.Text = "";
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Unauthorized)
        {
            SecureStorage.Default.Remove(MainPage.MemberTokenKey);
            var window = Window;
            if (Navigation.ModalStack.Count > 0)
                await Navigation.PopModalAsync(animated: false);
            if (window is not null)
                window.Page = new MainPage();
        }
        catch (WorkoutRequestException error)
        {
            status.Text = error.Message;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or Plugin.Maui.Health.Exceptions.HealthException)
        {
            status.Text = failure;
        }
        finally
        {
            busy = false;
            Body.IsEnabled = true;
        }
    }

    internal static Label Heading(string text, double size = 18)
    {
        var label = new Label { Text = text, FontSize = size, FontAttributes = FontAttributes.Bold };
        SemanticProperties.SetHeadingLevel(label, size >= 26 ? SemanticHeadingLevel.Level1 : SemanticHeadingLevel.Level2);
        return label;
    }

    internal static Label Text(string text) => new() { Text = text };

    internal static Button Action(string caption, Func<Task> action)
    {
        var button = TextAction(caption, action);
        if (WorkoutIcon.ForAction(caption) is { } glyph)
            WorkoutIcon.Apply(button, glyph, caption);
        return button;
    }

    internal static Button TextAction(string caption, Func<Task> action)
    {
        var button = new Button { Text = caption };
        button.Clicked += async (_, _) => await action();
        return button;
    }

    internal static Border Card(params View[] items)
    {
        var stack = new VerticalStackLayout { Spacing = 8 };
        foreach (var item in items)
            stack.Add(item);

        return new Border
        {
            Content = stack,
            Padding = 14,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }
        };
    }
}
