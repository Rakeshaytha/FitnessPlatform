using System.Globalization;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class PendingExerciseLogsPage(MemberTrainingApi api) : MemberContentPage("Pending workout logs")
{
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshAsync();
    }

    private Task RefreshAsync() => RunAsync(async () =>
    {
        var entries = await api.PendingExerciseLogsAsync();
        Body.Children.Clear();
        Body.Add(Heading("Pending workout logs"));
        var history = await api.PendingHistoryChangesAsync();
        var plans = await api.PendingPlanWorkoutsAsync();
        if (entries.Count == 0 && history.Count == 0 && plans.Count == 0) Body.Add(Text("There are no queued workout changes."));
        else Body.Add(TextAction("Sync queued logs", async () =>
        {
            await api.SyncPendingWorkoutAsync();
            await RefreshAsync();
        }));

        foreach (var plan in plans)
            Body.Add(Card(Text($"{plan.DayName} · plan workout pending sync")));

        foreach (var change in history)
            Body.Add(Card(Text(change.IsDelete ? "Manual workout deletion pending sync" : "Duration correction pending sync")));

        foreach (var pending in entries)
        {
            var entry = pending.Entry;
            var controls = new List<View>
            {
                Text(entry.RecordedAt?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "Queued exercise")
            };
            for (var index = 0; index < entry.Sets.Count; index++)
            {
                var slot = index;
                var set = entry.Sets[slot];
                controls.Add(Text($"Set {slot + 1} · {Describe(set)}"));
                if (pending.CanChange)
                    controls.Add(TextAction($"Edit set {slot + 1}", () => EditAsync(entry, slot)));
            }
            if (pending.CanChange)
                controls.Add(TextAction("Delete queued log", async () =>
                {
                    if (await DisplayAlertAsync("Delete queued exercise?", "The unsynced entry will be removed from this device.", "Delete", "Keep"))
                        await UpdateAsync(entry, null);
                }));
            else controls.Add(Text("An upload was attempted. Sync this entry before changing it."));
            Body.Add(Card(controls.ToArray()));
        }
        AddResults();
    }, "Could not open queued exercise logs.");

    private async Task EditAsync(LogExerciseRequest entry, int index)
    {
        var set = entry.Sets[index];
        var field = await DisplayActionSheetAsync("Choose a measurement", "Cancel", null,
            new[] { set.Reps.HasValue ? "Reps" : null, set.WeightKg.HasValue ? "Weight (kg)" : null,
                set.DurationSeconds.HasValue ? "Duration (seconds)" : null, set.DistanceMeters.HasValue ? "Distance (metres)" : null }
                .OfType<string>().ToArray());
        decimal? previous = field switch
        {
            "Reps" => set.Reps,
            "Weight (kg)" => set.WeightKg,
            "Duration (seconds)" => set.DurationSeconds,
            "Distance (metres)" => set.DistanceMeters,
            _ => null
        };
        if (!previous.HasValue) return;
        var value = await DisplayPromptAsync($"Edit {field}", "Enter the corrected value.",
            initialValue: previous.Value.ToString(CultureInfo.CurrentCulture), keyboard: Keyboard.Numeric, maxLength: 12);
        if (value is null) return;
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out var number))
        {
            await DisplayAlertAsync("Invalid measurement", "Enter a number and try again.", "OK");
            return;
        }
        var edited = field switch
        {
            "Reps" when number is >= 1 and <= 10000 && number == decimal.Truncate(number) => set with { Reps = (int)number },
            "Weight (kg)" when number is > 0 and <= 2000 => set with { WeightKg = number },
            "Duration (seconds)" when number is >= 1 and <= 86400 && number == decimal.Truncate(number) => set with { DurationSeconds = (int)number },
            "Distance (metres)" when number is >= 0 and <= 500000 => set with { DistanceMeters = number },
            _ => null
        };
        if (edited is null)
        {
            await DisplayAlertAsync("Invalid measurement", "Check the measurement and try again.", "OK");
            return;
        }
        var sets = entry.Sets.ToArray();
        sets[index] = edited;
        await UpdateAsync(entry, entry with { Sets = sets });
    }

    private async Task UpdateAsync(LogExerciseRequest entry, LogExerciseRequest? replacement)
    {
        if (!await api.ChangePendingExerciseAsync(entry, replacement))
            await DisplayAlertAsync("Log changed", "Refresh the queue. This exercise may already have been sent.", "OK");
        await RefreshAsync();
    }

    private static string Describe(LoggedExerciseSet set) => string.Join(" · ", new[]
    {
        set.Reps is int reps ? $"{reps} reps" : null,
        set.WeightKg is decimal weight ? $"{weight} kg" : null,
        set.DurationSeconds is int seconds ? $"{seconds} s" : null,
        set.DistanceMeters is decimal distance ? $"{distance} m" : null
    }.OfType<string>());
}
