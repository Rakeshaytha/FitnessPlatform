namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed class ExerciseElapsedClock(DateTime startedAtUtc)
{
    private DateTime? pausedAtUtc;
    private TimeSpan pausedTime;

    public event Action? Changed;

    public bool IsPaused => pausedAtUtc.HasValue;

    public void Toggle(DateTime now)
    {
        if (pausedAtUtc is { } paused)
        {
            pausedTime += now - paused;
            pausedAtUtc = null;
        }
        else
        {
            pausedAtUtc = now;
        }
        Changed?.Invoke();
    }

    public int ElapsedSeconds(DateTime now, DateTime? endedAtUtc = null)
    {
        var end = endedAtUtc ?? now;
        if (pausedAtUtc is { } paused && paused < end) end = paused;
        return (int)Math.Clamp((end - startedAtUtc - pausedTime).TotalSeconds, 0, int.MaxValue);
    }
}
