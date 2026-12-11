using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Infrastructure.Persistence;
using FitnessPlatform.IntegrationTests.WorkoutSessions;
using Microsoft.Extensions.DependencyInjection;

namespace FitnessPlatform.IntegrationTests;

public sealed class MarketPublishingIntegrationTests
{
    [Fact]
    public async Task AdminCanUnpublishCatalogsForOneMarketAndRestoreThem()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        using var uae = WorkoutSessionTestData.CreateClient(factory);
        using var india = WorkoutSessionTestData.CreateClient(factory);
        var assigned = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, uae);
        var indian = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var officer = await WorkoutSessionTestData.CreateAdminAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(india, indian.Email);
        await WorkoutSessionTestData.AuthenticateAsync(admin, officer.Email);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
        var profile = await db.UserProfiles.FindAsync(indian.ProfileId);
        profile!.CountryCode = "IN";
        await db.SaveChangesAsync();

        const string control = "/api/admin/content-publishing/";
        const string templates = "/api/member/workout-plans";
        const string exercises = "/api/exercise-library/groups";
        const string nutrition = "/api/v1/diet-templates";
        var preview = $"{templates}/{assigned.Plan.PlanId}/preview";
        var close = new UpdateMarketPublishing(false, false, false);
        Assert.Equal(HttpStatusCode.Forbidden, (await uae.PutAsJsonAsync(control + "AE", close)).StatusCode);
        Assert.True((await admin.GetFromJsonAsync<MarketPublishingState>(control + "AE"))!.Exercises);

        (await admin.PutAsJsonAsync(control + "AE", close)).EnsureSuccessStatusCode();
        var indianState = await admin.GetFromJsonAsync<MarketPublishingState>(control + "IN");
        Assert.True(indianState is { Exercises: true, WorkoutTemplates: true, Nutrition: true });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await uae.GetAsync(exercises)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await uae.GetAsync(nutrition)).StatusCode);
        (await india.GetAsync(exercises)).EnsureSuccessStatusCode();
        (await india.GetAsync(nutrition)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await uae.GetAsync(preview)).StatusCode);
        (await india.GetAsync(preview)).EnsureSuccessStatusCode();
        var hidden = await uae.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(templates + "/catalog?templatesOnly=true");
        Assert.Empty(hidden!.Items);
        (await uae.GetAsync(templates + "/active/details")).EnsureSuccessStatusCode();

        var history = await admin.GetFromJsonAsync<MarketPublishingAudit[]>(control + "AE/history");
        var change = Assert.Single(history!);
        Assert.Equal(officer.UserId, change?.OfficerId);
        Assert.True(change?.Before.WorkoutTemplates);
        Assert.False(change?.After.WorkoutTemplates);

        (await admin.PutAsJsonAsync(control + "AE", new UpdateMarketPublishing(true, true, true))).EnsureSuccessStatusCode();
        (await uae.GetAsync(exercises)).EnsureSuccessStatusCode();
        (await uae.GetAsync(nutrition)).EnsureSuccessStatusCode();
        (await uae.GetAsync(preview)).EnsureSuccessStatusCode();
    }
}
