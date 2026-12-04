using FitnessPlatform.Contracts.Exercises;
using SkiaSharp;

namespace FitnessPlatform.Api.Endpoints;

internal static class PhotoUpload
{
    internal const string Invalid = "Choose a valid JPEG, PNG or WebP photo up to 4 MB.";

    internal static bool TryNormalize(string? value, out string? result)
    {
        result = value;
        if (!PhotoReference.IsUpload(value)) return true;
        result = null;
        var separator = value!.IndexOf(',');
        if (separator < 0 || value.Length - separator - 1 > ((PhotoReference.MaxUploadBytes + 2) / 3) * 4 ||
            value[..separator] is not ("data:image/jpeg;base64" or "data:image/png;base64" or "data:image/webp;base64"))
            return false;

        try
        {
            var bytes = Convert.FromBase64String(value[(separator + 1)..]);
            if (bytes.Length > PhotoReference.MaxUploadBytes) return false;
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)
                || codec.Info.Width <= 0 || codec.Info.Height <= 0 || (long)codec.Info.Width * codec.Info.Height > 24_000_000)
                return false;

            using var original = SKBitmap.Decode(codec);
            if (original is null) return false;
            var scale = Math.Min(1.0, 512.0 / Math.Max(original.Width, original.Height));
            var size = new SKImageInfo(Math.Max(1, (int)(original.Width * scale)), Math.Max(1, (int)(original.Height * scale)));
            using var reduced = original.Resize(size, new SKSamplingOptions(SKFilterMode.Linear));
            if (reduced is null) return false;
            using var jpeg = reduced.Encode(SKEncodedImageFormat.Jpeg, 82);
            if (jpeg is null) return false;
            result = PhotoReference.JpegPrefix + Convert.ToBase64String(jpeg.ToArray());
            return PhotoReference.Display(result) is not null;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
