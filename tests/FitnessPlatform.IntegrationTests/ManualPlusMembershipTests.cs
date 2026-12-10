using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Infrastructure.Persistence;
using FitnessPlatform.IntegrationTests.WorkoutSessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FitnessPlatform.IntegrationTests;

public sealed class ManualPlusMembershipTests
{
    [Fact]
    public async Task DatabaseGrantActivatesOnlyTheSelectedMemberAndCanBeRevoked()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var free = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var other = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(free, other.Email);

        const string profileRoute = "/api/profiles/me";
        const string settingsRoute = "/api/member/settings";
        const string sessions = "/api/member/workout-sessions";
        Assert.False((await member.GetFromJsonAsync<UserProfileResponse>(profileRoute))!.HasActivePlusMembership);
        Assert.False((await free.GetFromJsonAsync<UserProfileResponse>(profileRoute))!.HasActivePlusMembership);

        await SetMembershipAsync(true);
        Assert.True((await member.GetFromJsonAsync<UserProfileResponse>(profileRoute))!.HasActivePlusMembership);
        Assert.False((await free.GetFromJsonAsync<UserProfileResponse>(profileRoute))!.HasActivePlusMembership);

        var preferred = new MemberAppSettings(AutoRestTimer: true, DefaultRestSeconds: 90)
        {
            TimerLevels = WorkoutTimerLevels.All
        };
        using var saveSettings = await member.PutAsJsonAsync(settingsRoute, preferred);
        saveSettings.EnsureSuccessStatusCode();
        Assert.Equal(preferred, await member.GetFromJsonAsync<MemberAppSettings>(settingsRoute));

        var exerciseId = fixture.Plan.StrengthExerciseId;
        using var log = await member.PostAsJsonAsync(sessions + "/log-exercise",
            new LogExerciseRequest(Guid.NewGuid(), exerciseId, "UTC", [new(Reps: 8, WeightKg: 25)]));
        log.EnsureSuccessStatusCode();
        var session = (await log.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>())!.Session;
        var records = await member.GetFromJsonAsync<WorkoutExercisePersonalRecordsResponse>($"{sessions}/exercises/{exerciseId}/personal-records");
        Assert.Equal(25m, records!.MaxWeightKg);
        var trend = await member.GetFromJsonAsync<List<WorkoutExerciseTrendPoint>>($"{sessions}/exercises/{exerciseId}/trend");
        Assert.Contains(trend!, point => point.WeightKg == 25m);
        var date = session.WorkoutDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var analytics = await member.GetFromJsonAsync<WorkoutAnalyticsResponse>(
            $"{sessions}/analytics?fromDate={date}&toDate={date}&grouping=Exercise");
        Assert.Contains(analytics!.Series, item => item.Key == exerciseId.ToString());

        await SetMembershipAsync(false);
        Assert.False((await member.GetFromJsonAsync<UserProfileResponse>(profileRoute))!.HasActivePlusMembership);
        Assert.Equal(preferred, await member.GetFromJsonAsync<MemberAppSettings>(settingsRoute));

        async Task SetMembershipAsync(bool enabled)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
            var updated = await db.UserProfiles.Where(item => item.Id == fixture.Member.ProfileId)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.HasActivePlusMembership, enabled));
            Assert.Equal(1, updated);
        }
    }
}
