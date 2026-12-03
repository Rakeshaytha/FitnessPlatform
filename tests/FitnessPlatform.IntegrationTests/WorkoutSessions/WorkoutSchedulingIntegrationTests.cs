using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutPlans;
using System.Net;
using System.Net.Http.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSchedulingIntegrationTests
{
    [Fact]
    public async Task EnabledPolicyLetsMemberMoveMissedWorkoutAndSaveUnits()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        var start = WorkoutSessionTestData.DefaultWorkoutDate.AddDays(-1);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member, startDate: start);
        var administrator = await WorkoutSessionTestData.CreateUserAsync(factory, "Admin", createProfile: false);
        await WorkoutSessionTestData.AuthenticateAsync(admin, administrator.Email);
        const string policyRoute = "/api/admin/workout-scheduling";
        var scheduleRoute = $"/api/member/workout-plans/training/{fixture.AssignmentId}/schedule";
        var setup = new WorkoutScheduleSetup(false, [start.DayOfWeek], WorkoutSessionTestData.DefaultTimeZoneId);

        using var forbidden = await member.PutAsJsonAsync(policyRoute, new SchedulingPolicy(true));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var enabled = await admin.PutAsJsonAsync(policyRoute, new SchedulingPolicy(true));
        enabled.EnsureSuccessStatusCode();

        using var configured = await member.PutAsJsonAsync(scheduleRoute, setup);
        configured.EnsureSuccessStatusCode();
        var schedule = await member.GetFromJsonAsync<WorkoutScheduleView>(scheduleRoute);
        Assert.NotNull(schedule);
        var missed = Assert.Single(schedule.Workouts, workout => workout.Status == "Missed");
        Assert.Equal(fixture.Plan.TrainingDayId, missed.DayId);
        var newDate = start.AddDays(2);

        using var moved = await member.PostAsJsonAsync(scheduleRoute + "/move",
            new MoveWorkoutDay(missed.DayId, missed.OriginalDate, newDate));
        moved.EnsureSuccessStatusCode();
        var updated = await member.GetFromJsonAsync<WorkoutScheduleView>(scheduleRoute);
        Assert.NotNull(updated);
        Assert.Equal(newDate, Assert.Single(updated.Workouts, workout => workout.OriginalDate == start).Date);

        const string settingsRoute = "/api/member/settings";
        var settings = new MemberAppSettings(true, true, true, true, 75);
        using var saved = await member.PutAsJsonAsync(settingsRoute, settings);
        saved.EnsureSuccessStatusCode();
        Assert.Equal(settings, await member.GetFromJsonAsync<MemberAppSettings>(settingsRoute));
        Assert.Equal(25m, settings.WeightInKg(settings.DisplayWeight(25m)));

        using var disabled = await admin.PutAsJsonAsync(policyRoute, new SchedulingPolicy());
        disabled.EnsureSuccessStatusCode();
        using var blocked = await member.PostAsJsonAsync(scheduleRoute + "/move",
            new MoveWorkoutDay(missed.DayId, missed.OriginalDate, newDate.AddDays(1)));
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
    }
}
