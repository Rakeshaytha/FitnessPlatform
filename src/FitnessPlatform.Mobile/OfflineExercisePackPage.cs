using System.Security.Cryptography;
using System.Text.Json;
using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class OfflineExercisePackPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private static string DirectoryPath => Path.Combine(FileSystem.AppDataDirectory, "exercise-guides");
    private static string PackPath(Guid id) => Path.Combine(DirectoryPath, $"{id:N}.json");

    public OfflineExercisePackPage(MemberTrainingApi api) : base("Downloaded exercise guides")
    {
        this.api = api;
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RunAsync(async () =>
        {
            Results.Children.Clear();
            if (!api.HasActivePlusMembership)
            {
                Results.Add(Text("Offline exercise guides are a RepPath Plus feature."));
                Results.Add(RepPathPlusPage.OpenButton(Navigation));
                return;
            }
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

    internal static async Task DownloadAsync(MemberTrainingApi api, ExerciseResponse exercise, Page page)
    {
        if (!api.HasActivePlusMembership)
        {
            await page.Navigation.PushAsync(new RepPathPlusPage());
            return;
        }

        var refs = new[] { exercise.ImageUrl, exercise.EndImageUrl, exercise.GifUrl };
        var assets = new Asset?[refs.Length];
#if ANDROID
        using var volume = new Android.OS.StatFs(FileSystem.AppDataDirectory);
        var free = volume.AvailableBytes;
#else
        var free = new DriveInfo(Path.GetPathRoot(FileSystem.AppDataDirectory)!).AvailableFreeSpace;
#endif
        var remaining = (int)Math.Clamp((free - 65536) / 2, 0, OfflineGuideMedia.MaxBytes);
        if (remaining == 0)
        {
            await AppControls.ShowNoticeAsync(page, "Insufficient storage", "Free up space before downloading this guide.");
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        for (var i = 0; i < refs.Length; i++)
        {
            byte[] content;
            if (PhotoReference.Display(refs[i]) is { } inline && PhotoReference.IsUpload(inline))
                content = OfflineGuideMedia.CheckImage(Convert.FromBase64String(inline[(inline.IndexOf(',') + 1)..]), remaining);
            else if (MemberPhotoPicker.ResolveMediaUri(refs[i]) is { } uri)
                content = await OfflineGuideMedia.ReadAsync(RepPathApi.Client, uri, remaining, timeout.Token);
            else
                continue;

            remaining -= content.Length;
            assets[i] = new Asset(content, Convert.ToHexString(SHA256.HashData(content)));
        }

        var hasMedia = assets.Any(asset => asset is not null);
        if (!hasMedia && string.IsNullOrWhiteSpace(exercise.Instructions) && string.IsNullOrWhiteSpace(exercise.Description))
        {
            await AppControls.ShowNoticeAsync(page, "No offline guide available", "This exercise has no images or written instructions to save.");
            return;
        }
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
        await AppControls.ShowNoticeAsync(page, "Guide downloaded",
            hasMedia ? "Open the guide from Downloaded exercise guides."
                : "Written instructions are available offline in Downloaded exercise guides.");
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
            Body.Add(new ExerciseFormGuide(pack.Exercise, media));
        }
    }
}
