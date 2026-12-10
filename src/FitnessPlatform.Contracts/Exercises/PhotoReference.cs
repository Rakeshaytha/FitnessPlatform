namespace FitnessPlatform.Contracts.Exercises;

public static class PhotoReference
{
    public const int MaxUploadBytes = 4 * 1024 * 1024;
    public const string JpegPrefix = "data:image/jpeg;base64,";

    public static bool IsUpload(string? value) => value?.StartsWith("data:image/", StringComparison.Ordinal) == true;

    public const string CatalogDirectory = "/exercise-media/";

    public static bool IsCatalogAsset(string? value)
    {
        if (value?.StartsWith(CatalogDirectory, StringComparison.Ordinal) != true) return false;
        var name = value[CatalogDirectory.Length..];
        var dot = name.LastIndexOf('.');
        return dot is > 0 and <= 120 && name[dot..] is ".jpg" or ".gif" &&
            name[..dot].All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
    }

    public static string? Display(string? value)
    {
        if (IsCatalogAsset(value)) return value;
        if (value?.StartsWith(JpegPrefix, StringComparison.Ordinal) == true && value.Length <= 256_000)
            return value;
        return value is { Length: <= 1000 } &&
            Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri.AbsoluteUri : null;
    }
}
