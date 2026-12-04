using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed record WorkoutAnalyticsSet(Guid SessionId, Guid ExerciseSessionId, DateOnly Date, Guid? PlanId, string PlanName,
    Guid ExerciseId, string ExerciseName, string MuscleGroup, string Equipment, int? Reps, decimal? WeightKg,
    int? DurationSeconds, string? ExerciseType = null, string? TrackingMode = null, string? HealthSource = null);

internal static class WorkoutAnalytics
{
    public static WorkoutAnalyticsResponse Build(List<WorkoutAnalyticsSet> sets, DateOnly from, DateOnly to,
        WorkoutAnalyticsGrouping grouping, WorkoutAnalyticsInterval interval)
    {
        var series = sets.GroupBy(set => Group(set, grouping).Key, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var label = Group(group.MaxBy(set => set.Date)!, grouping).Label;
                var points = Timeline(group, interval);
                return new WorkoutAnalyticsSeries(group.Key, label, Summarize(group), points);
            })
            .OrderBy(item => item.Label, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Key, StringComparer.Ordinal)
            .ToList();
        return new WorkoutAnalyticsResponse(from, to, interval, Summarize(sets), series)
        {
            OverallPoints = grouping == WorkoutAnalyticsGrouping.Overall ? series.FirstOrDefault()?.Points ?? [] : Timeline(sets, interval)
        };
    }

    private static List<WorkoutAnalyticsPoint> Timeline(IEnumerable<WorkoutAnalyticsSet> sets, WorkoutAnalyticsInterval interval) =>
        sets.GroupBy(set => PeriodStart(set.Date, interval)).OrderBy(period => period.Key)
            .Select(period => new WorkoutAnalyticsPoint(period.Key, Summarize(period))).ToList();

    private static (string Key, string Label) Group(WorkoutAnalyticsSet set, WorkoutAnalyticsGrouping grouping) => grouping switch
    {
        WorkoutAnalyticsGrouping.Plan when set.PlanId is null && set.HealthSource is { } provider => Category(provider, "Imported workout"),
        WorkoutAnalyticsGrouping.Plan => set.PlanId is Guid plan
            ? (plan.ToString(), Fallback(set.PlanName, "Unnamed plan")) : ("standalone", "Standalone exercises"),
        WorkoutAnalyticsGrouping.Exercise when set.ExerciseId == Guid.Empty && set.HealthSource is not null => Category(set.ExerciseName, "Imported cardio"),
        WorkoutAnalyticsGrouping.Exercise => (set.ExerciseId.ToString(), Fallback(set.ExerciseName, "Unnamed exercise")),
        WorkoutAnalyticsGrouping.MuscleGroup => Category(set.MuscleGroup, "Unspecified muscle group"),
        WorkoutAnalyticsGrouping.BodyPart => Category(ExerciseBodyRegion.FromMuscleGroup(set.MuscleGroup), "Other or unspecified"),
        WorkoutAnalyticsGrouping.Weekday => (set.Date.DayOfWeek.ToString(), set.Date.DayOfWeek.ToString()),
        WorkoutAnalyticsGrouping.Equipment => Category(set.Equipment, "Unspecified equipment"),
        WorkoutAnalyticsGrouping.Source when set.HealthSource is { } source => Category(source, "Imported workout"),
        WorkoutAnalyticsGrouping.Source => set.PlanId.HasValue ? ("plan", "Workout plan") : ("direct", "Direct exercise log"),
        _ => ("all", "All workouts")
    };

    private static (string Key, string Label) Category(string value, string missing) =>
        string.IsNullOrWhiteSpace(value) ? ("unspecified", missing) : ($"category:{value.Trim()}", value.Trim());

    private static string Fallback(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static DateOnly PeriodStart(DateOnly date, WorkoutAnalyticsInterval interval) => interval switch
    {
        WorkoutAnalyticsInterval.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
        WorkoutAnalyticsInterval.Month => new DateOnly(date.Year, date.Month, 1),
        _ => date
    };

    private static WorkoutAnalyticsTotals Summarize(IEnumerable<WorkoutAnalyticsSet> source)
    {
        var sessions = new HashSet<Guid>();
        var dates = new HashSet<DateOnly>();
        var exercises = new HashSet<Guid>();
        int? peakReps = null;
        var sets = 0;
        long? reps = null;
        long? seconds = null;
        long cardioSeconds = 0;
        decimal? volume = null;
        decimal? peakWeight = null;
        foreach (var set in source)
        {
            sessions.Add(set.SessionId);
            dates.Add(set.Date);
            if (set.ExerciseSessionId != Guid.Empty)
            {
                exercises.Add(set.ExerciseSessionId);
                sets++;
            }
            if (set.Reps is int count)
            {
                reps = (reps ?? 0) + count;
                peakReps = Math.Max(peakReps ?? count, count);
            }
            if (set.DurationSeconds is int duration)
            {
                seconds = (seconds ?? 0) + duration;
                if (ExerciseLoggingDefaults.IsCardio(set.ExerciseName, set.ExerciseType, set.TrackingMode))
                    cardioSeconds += duration;
            }
            if (set.WeightKg is decimal weight)
            {
                peakWeight = Math.Max(peakWeight ?? weight, weight);
                if (set.Reps is > 0)
                    volume = (volume ?? 0) + weight * set.Reps.Value;
            }
        }

        return new WorkoutAnalyticsTotals(sessions.Count, sets, reps, volume, peakWeight, seconds) { TrainingDays = dates.Count, ExercisesPerformed = exercises.Count, PeakReps = peakReps, CardioSeconds = cardioSeconds };
    }
}
