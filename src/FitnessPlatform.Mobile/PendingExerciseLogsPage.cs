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
        var history = await api.PendingHistoryItemsAsync();
        var plans = await api.PendingPlanWorkoutItemsAsync();
        var total = entries.Count + history.Count + plans.Count;
        var conflicts = entries.Count(e => e.Issue is not null) + history.Count(h => h.Issue is not null) + plans.Count(p => p.Issue is not null);
        if (total == 0) Body.Add(Text("There are no queued workout changes."));
        else
        {
            Body.Add(Text(conflicts > 0
                ? $"{total} queued item(s), including {conflicts} needing attention."
                : $"{total} queued item(s) waiting to sync."));
            Body.Add(TextAction("Sync queued logs", async () =>
            {
                await api.SyncPendingWorkoutAsync();
                await RefreshAsync();
            }));
        }

        foreach (var item in plans)
        {
            var plan = item.Draft;
            var controls = new List<View>
            {
                Text($"{plan.DayName} · plan workout pending sync ({plan.Exercises.Count} exercise(s))")
            };
            if (item.Issue is { } issue)
            {
                controls.Add(Text($"Needs attention (HTTP {issue.StatusCode}): {issue.Message}"));
                controls.Add(TextAction("Retry sync", async () =>
                {
                    await api.RetryOfflinePlanWorkoutAsync(plan.SessionId);
                    await RefreshAsync();
                }));
                controls.Add(TextAction("Discard local workout", async () =>
                {
                    if (await DisplayAlertAsync("Discard local workout?", "This unsynced plan workout will be removed from this device.", "Discard", "Keep"))
                    {
                        await api.DiscardOfflinePlanWorkoutAsync(plan.SessionId);
                        await RefreshAsync();
                    }
                }));
            }
            Body.Add(Card(controls.ToArray()));
        }

        foreach (var item in history)
        {
            var change = item.Change;
            var controls = new List<View>
            {
                Text(change.IsDelete ? "Manual workout deletion pending sync" : "Duration correction pending sync")
            };
            if (item.Issue is { } issue)
            {
                controls.Add(Text($"Needs attention (HTTP {issue.StatusCode}): {issue.Message}"));
                controls.Add(TextAction("Retry sync", async () =>
                {
                    await api.RetryHistoryChangeAsync(change.SessionId);
                    await RefreshAsync();
                }));
                controls.Add(TextAction("Keep server version", async () =>
                {
                    if (await DisplayAlertAsync("Keep server version?", "Your queued local change will be discarded and the server record will be kept.", "Keep server version", "Cancel"))
                    {
                        await api.DiscardHistoryChangeAsync(change.SessionId);
                        await RefreshAsync();
                    }
                }));
            }
            Body.Add(Card(controls.ToArray()));
        }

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
            if (pending.Issue is { } issue)
            {
                controls.Add(Text($"Needs attention (HTTP {issue.StatusCode}): {issue.Message}"));
                controls.Add(TextAction("Retry sync", async () =>
                {
                    await api.RetryPendingExerciseAsync(entry.EntryId);
                    await RefreshAsync();
                }));
                controls.Add(TextAction("Discard queued log", async () =>
                {
                    if (await DisplayAlertAsync("Discard queued exercise?", "This unsynced entry will be removed from this device.", "Discard", "Keep"))
                    {
                        await api.DiscardPendingExerciseAsync(entry.EntryId);
                        await RefreshAsync();
                    }
                }));
            }
            else if (pending.CanChange)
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
