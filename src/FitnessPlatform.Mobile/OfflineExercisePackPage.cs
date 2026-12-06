using System.Security.Cryptography;
using System.Text.Json;
using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class OfflineExercisePackPage : MemberContentPage
{
    private const int MaxBytes = 12 * 1024 * 1024;
    private static string DirectoryPath => Path.Combine(FileSystem.AppDataDirectory, "exercise-guides");
    private static string PackPath(Guid id) => Path.Combine(DirectoryPath, $"{id:N}.json");

    public OfflineExercisePackPage() : base("Downloaded exercise guides") => AddResults();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RunAsync(async () =>
        {
            Results.Children.Clear();
            if (Directory.Exists(DirectoryPath))
            {
                foreach (var file in Directory.EnumerateFiles(DirectoryPath, "*.json"))
                {
                    using var stream = File.OpenRead(file);
                    Pack? pack;
                    try { pack = await JsonSerializer.DeserializeAsync<Pack>(stream); }
                    catch (JsonException) { continue; }
                    if (pack is null) continue;
                    Results.Add(Card(Heading(pack.Exercise.Name), Text($"{new FileInfo(file).Length / 1024.0:N0} KB on device"),
                        TextAction("Open offline guide", () => Navigation.PushAsync(new SavedGuidePage(pack))),
                        TextAction("Remove download", async () =>
                        {
                            if (!await DisplayAlertAsync("Remove download?", pack.Exercise.Name, "Remove", "Keep")) return;
                            File.Delete(file);
                            OnAppearing();
                        })));
                }
            }
            if (Results.Children.Count == 0) Results.Add(Text("No exercise guides downloaded."));
        }, "Could not load downloaded guides.");
    }

    internal static async Task DownloadAsync(ExerciseResponse exercise, Page page)
    {
        var refs = new[] { exercise.ImageUrl, exercise.EndImageUrl, exercise.GifUrl };
        var assets = new Asset?[refs.Length];
        long bytes = 0;
        for (var i = 0; i < refs.Length; i++)
        {
            if (!PhotoReference.IsCatalogAsset(refs[i]) || MemberPhotoPicker.ResolveMediaUri(refs[i]) is not { } uri)
                continue;
            using var request = new HttpRequestMessage(HttpMethod.Head, uri);
            using var response = await RepPathApi.Client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is not long length || length <= 0 || length > MaxBytes - bytes)
                throw new HttpRequestException("Invalid exercise guide size.");
            bytes += length;
        }
#if ANDROID
        using var volume = new Android.OS.StatFs(FileSystem.AppDataDirectory);
        var free = volume.AvailableBytes;
#else
        var free = new DriveInfo(Path.GetPathRoot(FileSystem.AppDataDirectory)!).AvailableFreeSpace;
#endif
        var estimated = bytes * 2 + 65536;
        if (free < estimated)
        {
            await page.DisplayAlertAsync("Insufficient storage", "Free up space before downloading this guide.", "OK");
            return;
        }
        if (!await page.DisplayAlertAsync("Download exercise guide",
                $"Estimated storage {estimated / 1024.0:N0} KB. Available space {free / 1048576.0:N0} MB.",
                "Download", "Cancel"))
            return;

        long downloaded = 0;
        for (var i = 0; i < refs.Length; i++)
        {
            if (!PhotoReference.IsCatalogAsset(refs[i]) || MemberPhotoPicker.ResolveMediaUri(refs[i]) is not { } uri)
                continue;
            using var response = await RepPathApi.Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync();
            using var output = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await input.ReadAsync(buffer)) != 0)
            {
                downloaded += count;
                if (downloaded > bytes)
                    throw new HttpRequestException("The exercise guide changed during download.");
                output.Write(buffer, 0, count);
            }
            var content = output.ToArray();
            if (content.LongLength != response.Content.Headers.ContentLength || content.Length == 0)
                throw new HttpRequestException("The exercise guide download is incomplete.");
            assets[i] = new Asset(content, Convert.ToHexString(SHA256.HashData(content)));
        }
        if (downloaded != bytes)
            throw new HttpRequestException("The exercise guide download is incomplete.");

        Directory.CreateDirectory(DirectoryPath);
        var path = PackPath(exercise.Id);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = File.Create(temporary))
                await JsonSerializer.SerializeAsync(stream, new Pack(exercise, assets));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
        await page.DisplayAlertAsync("Guide downloaded", "Open it from Downloaded exercise guides.", "OK");
    }

    private sealed record Asset(byte[] Content, string Sha256)
    {
        public ImageSource? Image() => Convert.ToHexString(SHA256.HashData(Content)) == Sha256
            ? ImageSource.FromStream(() => new MemoryStream(Content, writable: false))
            : null;
    }

    private sealed record Pack(ExerciseResponse Exercise, Asset?[] Assets);

    private sealed class SavedGuidePage : MemberContentPage
    {
        public SavedGuidePage(Pack pack) : base(pack.Exercise.Name)
        {
            var media = pack.Assets.Select(asset => asset?.Image()).ToArray();
            if (pack.Assets.Where((asset, index) => asset is not null && media[index] is null).Any())
                Body.Add(Text("Some downloaded media is damaged. Written instructions are still available."));
            Body.Add(new ExerciseFormGuide(pack.Exercise, this, media));
        }
    }
}
