using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed record ExerciseAnalyticsScope(DateOnly? From = null, DateOnly? To = null,
    Guid? AssignmentId = null, WorkoutAnalyticsInterval Interval = WorkoutAnalyticsInterval.Day,
    int InitialMetric = 0, bool IncludeCompleted = true)
{
    internal string TrendPath(Guid exerciseId)
    {
        var query = new List<string>();
        if (From is DateOnly from) query.Add(FormattableString.Invariant($"fromDate={from:yyyy-MM-dd}"));
        if (To is DateOnly to) query.Add(FormattableString.Invariant($"toDate={to:yyyy-MM-dd}"));
        if (AssignmentId is Guid assignment) query.Add($"assignmentId={assignment}");
        var route = $"{MemberTrainingApi.SessionsPath}/exercises/{exerciseId}/trend";
        return query.Count == 0 ? route : $"{route}?{string.Join('&', query)}";
    }

    internal DateOnly PeriodStart(DateOnly date) => Interval switch
    {
        WorkoutAnalyticsInterval.Month => new(date.Year, date.Month, 1),
        WorkoutAnalyticsInterval.Week => date.AddDays(-((int)date.DayOfWeek + 6) % 7),
        _ => date
    };
}
