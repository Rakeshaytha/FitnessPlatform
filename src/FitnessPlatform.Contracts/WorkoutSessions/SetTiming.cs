using System.Diagnostics;

namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed class SetTiming
{
    private readonly Stopwatch clock = new();
    private TimeSpan repStart;
    private bool resumeAfterExercise;
    public bool IsExercisePaused { get; private set; }
    public bool HasStarted { get; private set; }
    public bool IsRunning => clock.IsRunning;
    public TimeSpan Elapsed => clock.Elapsed;
    public TimeSpan CurrentRep => Elapsed - repStart;
    public TimeSpan? LastRep { get; private set; }
    public int CompletedReps { get; private set; }
    public int? ElapsedSeconds => Elapsed.TotalSeconds >= 1 ? (int)Math.Min(86400, Elapsed.TotalSeconds) : null;
    public int? RecordedReps => CompletedReps > 0 ? CompletedReps : null;

    public void StartWhenReady(bool waitingForRest)
    {
        if (HasStarted || IsExercisePaused || waitingForRest) return;
        HasStarted = true;
        clock.Start();
    }

    public void Toggle()
    {
        if (IsExercisePaused) return;
        if (IsRunning) Stop();
        else
        {
            HasStarted = true;
            clock.Start();
        }
    }

    public void SetExercisePaused(bool paused)
    {
        if (paused == IsExercisePaused) return;
        IsExercisePaused = paused;
        if (paused)
        {
            resumeAfterExercise = IsRunning;
            clock.Stop();
        }
        else if (resumeAfterExercise)
        {
            resumeAfterExercise = false;
            clock.Start();
        }
    }

    public void Stop()
    {
        resumeAfterExercise = false;
        clock.Stop();
    }

    public void Reset()
    {
        if (IsExercisePaused) return;
        if (IsRunning) clock.Restart();
        else clock.Reset();
        repStart = TimeSpan.Zero;
        LastRep = null;
        CompletedReps = 0;
    }

    public void CompleteRep()
    {
        var now = Elapsed;
        if (!IsRunning || now <= repStart || CompletedReps >= 10000) return;
        LastRep = now - repStart;
        repStart = now;
        CompletedReps++;
    }
}
