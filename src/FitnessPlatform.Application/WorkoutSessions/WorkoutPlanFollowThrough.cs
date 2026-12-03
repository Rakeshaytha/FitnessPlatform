using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed record AnalyticsAssignment(Guid Id, string Name, DateOnly Start, DateOnly? End, int DaysPerWeek, int Weeks);

public sealed record AnalyticsPlanSession(Guid AssignmentId, DateOnly Date, int PlannedExercises, int CompletedExercises);

internal static class WorkoutPlanFollowThrough
{
    public static IReadOnlyList<WorkoutPlanAdherence> Build(IEnumerable<AnalyticsAssignment> assignments,
        IEnumerable<AnalyticsPlanSession> sessions, DateOnly from, DateOnly to, DateOnly today)
    {
        var byAssignment = sessions.ToLookup(session => session.AssignmentId);
        var results = new List<WorkoutPlanAdherence>();
        foreach (var assignment in assignments)
        {
            if (assignment.DaysPerWeek is < 1 or > 7 || assignment.Weeks < 1)
                continue;

            var planStart = assignment.Start.DayNumber;
            var planEnd = Math.Min(assignment.End?.DayNumber ?? DateOnly.MaxValue.DayNumber,
                planStart + 7L * assignment.Weeks - 1);
            var windowStart = Math.Max(planStart, from.DayNumber);
            var windowEnd = Math.Min(planEnd, to.DayNumber);
            if (windowStart > windowEnd)
                continue;

            var logs = byAssignment[assignment.Id]
                .Where(item => item.Date.DayNumber >= windowStart && item.Date.DayNumber <= windowEnd).ToList();
            var dates = logs.Select(item => item.Date.DayNumber).ToHashSet();
            var elapsedEnd = Math.Min(windowEnd, today.DayNumber - 1);
            var firstWeek = planStart + (windowStart - planStart + 6) / 7 * 7;
            var target = 0;
            var credited = 0;
            for (var weekStart = firstWeek; weekStart + 6 <= elapsedEnd; weekStart += 7)
            {
                target += assignment.DaysPerWeek;
                var loggedDays = 0;
                for (var day = weekStart; day < weekStart + 7; day++)
                    if (dates.Contains(day)) loggedDays++;

                credited += Math.Min(loggedDays, assignment.DaysPerWeek);
            }

            var currentWeekTarget = today >= from && today <= to && today.DayNumber >= planStart && today.DayNumber <= planEnd
                ? assignment.DaysPerWeek : (int?)null;
            var currentWeekStart = planStart + (today.DayNumber - planStart) / 7 * 7;
            var completedThisWeek = currentWeekTarget.HasValue
                ? byAssignment[assignment.Id]
                    .Where(item => item.Date.DayNumber >= currentWeekStart && item.Date <= today)
                    .Select(item => item.Date).Distinct().Count()
                : 0;

            results.Add(new WorkoutPlanAdherence(assignment.Id, assignment.Name, assignment.Start,
                assignment.DaysPerWeek, dates.Count, target, credited,
                logs.Sum(item => item.PlannedExercises), logs.Sum(item => item.CompletedExercises))
            {
                CurrentWeekTarget = currentWeekTarget,
                CurrentWeekCompleted = completedThisWeek
            });
        }

        return results.OrderByDescending(item => item.StartDate).ThenBy(item => item.PlanName).ToList();
    }
}
