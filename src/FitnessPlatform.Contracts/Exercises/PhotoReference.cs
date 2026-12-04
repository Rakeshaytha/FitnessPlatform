namespace FitnessPlatform.Contracts.Exercises;

public static class PhotoReference
{
    public const int MaxUploadBytes = 4 * 1024 * 1024;
    public const string JpegPrefix = "data:image/jpeg;base64,";

    public static bool IsUpload(string? value) => value?.StartsWith("data:image/", StringComparison.Ordinal) == true;

    public static string? Display(string? value)
    {
        if (value?.StartsWith(JpegPrefix, StringComparison.Ordinal) == true && value.Length <= 256_000)
            return value;
        return value is { Length: <= 1000 } &&
            Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri.AbsoluteUri : null;
    }
}
