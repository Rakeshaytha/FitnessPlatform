using System;
using System.Collections.Generic;
using System.Text;

namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed class WorkoutSessionConcurrencyRequest
{
    public bool AllowIndependentExercises { get; set; }

    public bool FinishUnfinishedExercises { get; set; }

    public bool SkipPendingSets { get; set; }

    public string RowVersion { get; set; } = string.Empty;
}
