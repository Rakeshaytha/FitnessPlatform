using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class MemberPhotoPicker : VerticalStackLayout
{
    private readonly Image preview = new() { WidthRequest = 80, HeightRequest = 80, Aspect = Aspect.AspectFill };
    private readonly Label status = new();
    private readonly Button clear;
    private string? value;

    internal MemberPhotoPicker(string label)
    {
        Spacing = 6;
        var pick = MemberContentPage.TextAction("Upload photo", () => PickAsync(capture: false));
        clear = MemberContentPage.TextAction("Remove photo", () =>
        {
            Value = "";
            return Task.CompletedTask;
        });
        Children.Add(new Label { Text = $"{label} (optional)" });
        Children.Add(WorkoutIcon.Header(pick, clear));
        if (MediaPicker.Default.IsCaptureSupported)
            Children.Add(MemberContentPage.TextAction("Take photo", () => PickAsync(capture: true)));
        Children.Add(preview);
        Children.Add(status);
        Value = null;
    }

    internal string? Value
    {
        get => value;
        set
        {
            this.value = value;
            preview.Source = PhotoSource(value);
            preview.IsVisible = clear.IsVisible = preview.Source is not null;
            status.IsVisible = false;
        }
    }

    internal static ImageSource? PhotoSource(string? photo)
    {
        if (PhotoReference.IsUpload(photo) && photo!.IndexOf(',') is var separator && separator >= 0)
        {
            try
            {
                var bytes = Convert.FromBase64String(photo[(separator + 1)..]);
                return ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
            }
            catch (FormatException) { return null; }
        }
        return ResolveMediaUri(photo) is { } uri ? ImageSource.FromUri(uri) : null;
    }

    internal static Uri? ResolveMediaUri(string? photo)
    {
        if (PhotoReference.IsCatalogAsset(photo) && RepPathApi.Client.BaseAddress is { } api)
            return new Uri(api, photo);
        return Uri.TryCreate(PhotoReference.Display(photo), UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
            ? url : null;
    }

    private async Task PickAsync(bool capture)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        try
        {
            var file = capture
                ? await MediaPicker.Default.CapturePhotoAsync()
                : await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images, PickerTitle = "Choose a photo" });
            if (file is null) return;
            var mime = Path.GetExtension(file.FileName).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => null
            };
            if (mime is null) throw new IOException();
            await using var input = await file.OpenReadAsync();
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            while (await input.ReadAsync(buffer) is var length && length > 0)
            {
                if (output.Length + length > PhotoReference.MaxUploadBytes) throw new IOException();
                output.Write(buffer, 0, length);
            }
            Value = $"data:{mime};base64,{Convert.ToBase64String(output.ToArray())}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Microsoft.Maui.ApplicationModel.PermissionException or FeatureNotSupportedException)
        {
            status.Text = "Choose an accessible JPEG, PNG or WebP photo up to 4 MB.";
            status.IsVisible = true;
        }
        finally { IsEnabled = true; }
    }
}
