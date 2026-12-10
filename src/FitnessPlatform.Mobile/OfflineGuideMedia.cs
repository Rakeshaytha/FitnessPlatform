namespace FitnessPlatform.Mobile;

internal static class OfflineGuideMedia
{
    internal const int MaxBytes = 12 * 1024 * 1024;

    internal static async Task<byte[]> ReadAsync(HttpClient client, Uri uri, int remaining, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var length = response.Content.Headers.ContentLength;
        if (length > remaining) throw new InvalidDataException("The guide exceeds the 12 MB download limit.");

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var buffer = new byte[16384];
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken)) != 0)
        {
            if (count > remaining - output.Length)
                throw new InvalidDataException("The guide exceeds the 12 MB download limit.");
            output.Write(buffer, 0, count);
        }
        if (length.HasValue && output.Length != length)
            throw new InvalidDataException("A guide image was only partially downloaded.");
        return CheckImage(output.ToArray(), remaining);
    }

    internal static byte[] CheckImage(byte[] data, int remaining)
    {
        if (data.Length > remaining) throw new InvalidDataException("The guide exceeds the 12 MB download limit.");
        ReadOnlySpan<byte> image = data;
        var supported = image.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })
            || image.StartsWith("GIF87a"u8) || image.StartsWith("GIF89a"u8)
            || image.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })
            || (image.Length >= 12 && image.StartsWith("RIFF"u8) && image[8..].StartsWith("WEBP"u8));
        if (!supported) throw new InvalidDataException("An exercise guide image could not be read.");
        return data;
    }
}
