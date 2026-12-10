using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Contracts.Profiles;

[Flags]
public enum WorkoutTimerLevels
{
    None = 0,
    Workout = 1,
    Exercise = 2,
    Set = 4,
    Rep = 8,
    Rest = 16,
    All = Workout | Exercise | Set | Rep | Rest
}

public sealed record MemberAppSettings(bool UsePounds = false, bool UseMiles = false, bool TimerInMinutes = false,
    bool AutoRestTimer = false, int DefaultRestSeconds = 60)
{
    public WorkoutTimerLevels? TimerLevels { get; init; }
    public bool ShowsTimer(WorkoutTimerLevels level) => ((TimerLevels ?? WorkoutTimerLevels.Rest) & level) == level;

    private const decimal PoundsPerKg = 2.2046226218487757m;
    private const decimal MilesPerMetre = 0.000621371192237334m;

    public string WeightUnit => UsePounds ? "lb" : "kg";
    public string DistanceUnit => UseMiles ? "mi" : "km";
    public string DurationInputUnit => TimerInMinutes ? "m:ss" : "seconds";
    public string FormatWeight(decimal kilograms) => $"{DisplayWeight(kilograms):0.###} {WeightUnit}";
    public string FormatDistance(decimal metres) => $"{DisplayDistance(metres):0.######} {DistanceUnit}";
    public decimal DisplayWeight(decimal kilograms) => Math.Round(UsePounds ? kilograms * PoundsPerKg : kilograms, 3);
    public decimal WeightInKg(decimal weight) => Math.Round(UsePounds ? weight / PoundsPerKg : weight, 3);
    public decimal DisplayDistance(decimal metres) => UseMiles ? metres * MilesPerMetre : metres / 1000;
    public decimal DistanceInMetres(decimal distance) => Math.Round(UseMiles ? distance / MilesPerMetre : distance * 1000, 2);
    public string DescribeSet(WorkoutExerciseTrendPoint set) => string.Join(" · ", new[]
    {
        set.WeightKg is decimal kg ? FormatWeight(kg) : null,
        set.Reps is int reps ? $"{reps} reps" : null,
        set.DurationSeconds is int duration ? FormatTimer(duration) : null
    }.OfType<string>());

    public string FormatMetric(decimal value, WorkoutAnalyticsMetric metric) => metric switch
    {
        WorkoutAnalyticsMetric.Volume or WorkoutAnalyticsMetric.PeakWeight => $"{DisplayWeight(value):#,0.##} {WeightUnit}",
        WorkoutAnalyticsMetric.ExerciseTime => FormatTimer((int)value),
        WorkoutAnalyticsMetric.CardioMinutes => FormatTimer((int)Math.Round(value * 60)),
        _ => value.ToString("#,0.##")
    };

    public decimal DisplayMetric(decimal value, WorkoutAnalyticsMetric metric) =>
        metric is WorkoutAnalyticsMetric.Volume or WorkoutAnalyticsMetric.PeakWeight ? DisplayWeight(value) : value;

    public string DescribeImprovement(WorkoutImprovement improvement) =>
        $"{improvement.ExerciseName} · {improvement.ExtraReps} more {(improvement.ExtraReps == 1 ? "rep" : "reps")} at {DisplayWeight(improvement.WeightKg):0.###} {WeightUnit}";

    public string FormatDurationInput(int seconds) => TimerInMinutes
        ? FormattableString.Invariant($"{seconds / 60}:{seconds % 60:00}")
        : seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string FormatTimer(int seconds) => TimerInMinutes ? FormatDurationInput(seconds) : $"{seconds} s";

    public string FormatTimerWithTenths(double elapsed)
    {
        var totalTenths = (long)(Math.Clamp(elapsed, 0, int.MaxValue) * 10);
        var seconds = (int)(totalTenths / 10);
        var tenths = totalTenths % 10;
        return TimerInMinutes ? $"{FormatDurationInput(seconds)}.{tenths}" : $"{seconds}.{tenths} s";
    }
}
