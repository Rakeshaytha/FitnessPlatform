using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.UnitTests;

public sealed class ExerciseLoggingDefaultsTests
{
    [Theory]
    [InlineData("25:00", 1500)]
    [InlineData("1:05:30", 3930)]
    [InlineData("1500", 1500)]
    [InlineData("24:00:00", 86400)]
    [InlineData("", null)]
    public void DurationAcceptsSecondsAndClockFormats(string input, int? expected)
    {
        Assert.True(ExerciseLoggingDefaults.TryParseDuration(input, out var seconds));
        Assert.Equal(expected, seconds);
    }

    [Theory]
    [InlineData("25:60")]
    [InlineData("25:5")]
    [InlineData("-1")]
    [InlineData("24:00:01")]
    public void InvalidDurationIsRejected(string input) =>
        Assert.False(ExerciseLoggingDefaults.TryParseDuration(input, out _));

    [Theory]
    [InlineData("Treadmill walk", null, null, true)]
    [InlineData("Elliptical", "Strength", null, true)]
    [InlineData("Rowing", "Cardio", null, true)]
    [InlineData("Leg press", "Strength", null, false)]
    [InlineData("Push-up", null, 30, true)]
    public void ExerciseMetadataAndPlanTargetsChooseTheEntryOrder(string name, string? type, int? duration, bool expected) =>
        Assert.Equal(expected, ExerciseLoggingDefaults.PrefersDuration(name, type, duration));
    [Theory]
    [InlineData(ExerciseSetMode.Strength, 8, null, null, false)]
    [InlineData(ExerciseSetMode.Strength, 8, 10, null, true)]
    [InlineData(ExerciseSetMode.Bodyweight, 8, null, null, true)]
    [InlineData(ExerciseSetMode.Bodyweight, null, null, 30, false)]
    [InlineData(ExerciseSetMode.Hold, 8, null, null, false)]
    [InlineData(ExerciseSetMode.Hold, null, null, 30, true)]
    [InlineData(ExerciseSetMode.Cardio, null, null, 480, true)]
    public void RequiredMeasurementsFollowTrackingMode(ExerciseSetMode mode, int? reps, int? weight, int? duration, bool valid) =>
        Assert.Equal(valid, mode.ValidateSet(reps, weight, duration) is null);

    [Fact]
    public void ConfiguredModeOverridesNameEquipmentAndPlanTarget() =>
        Assert.Equal(ExerciseSetMode.Bodyweight,
            ExerciseLoggingDefaults.ResolveMode("Plank", "Cardio", "Dumbbell", "Bodyweight", 30));

    [Fact]
    public void DisplayPreferencesConvertValuesAndRoundTripToStorageUnits()
    {
        var settings = new FitnessPlatform.Contracts.Profiles.MemberAppSettings(
            UsePounds: true, UseMiles: true, TimerInMinutes: true);
        Assert.EndsWith(" lb", settings.FormatWeight(10));
        Assert.Equal(10m, settings.WeightInKg(settings.DisplayWeight(10)));
        Assert.Equal(1609.34m, settings.DistanceInMetres(1));
        Assert.Equal("1:05", settings.FormatTimer(65));
        Assert.Equal("1:05.5", settings.FormatTimerWithTenths(65.5));

        var defaults = new FitnessPlatform.Contracts.Profiles.MemberAppSettings();
        Assert.Equal("km", defaults.DistanceUnit);
        Assert.Equal("65 s", defaults.FormatTimer(65));
        Assert.Equal("65.5 s", defaults.FormatTimerWithTenths(65.5));
    }
}
