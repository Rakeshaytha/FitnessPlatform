using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Infrastructure.Persistence;
using FitnessPlatform.IntegrationTests.WorkoutSessions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.IntegrationTests;

public sealed class MarketPlanningIntegrationTests
{
    [Theory]
    [InlineData("AE", "IN")]
    [InlineData("IN", "AE")]
    public async Task PlanningSwitchAffectsOnlyConfiguredMarket(string disabled, string enabled)
    {
        using var baseFactory = WorkoutSessionTestData.CreateFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { [$"Markets:{disabled}:PlanningEnabled"] = "false" })));
        using var member = factory.CreateClient();
        var user = await WorkoutSessionTestData.CreateMemberAsync(baseFactory);
        await WorkoutSessionTestData.AuthenticateAsync(member, user.Email);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
        var profile = await db.UserProfiles.SingleAsync(item => item.Id == user.ProfileId);
        profile.CountryCode = disabled;
        await db.SaveChangesAsync();

        using var suggestions = await member.GetAsync("/api/member/planning-suggestions");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, suggestions.StatusCode);
        Assert.Contains("MARKET_PLANNING_DISABLED", await suggestions.Content.ReadAsStringAsync());
        using var blocked = await member.PostAsJsonAsync("/api/member/workout-plans/custom", new CreateWorkoutPlanRequest());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, blocked.StatusCode);
        using var history = await member.GetAsync("/api/member/workout-sessions/history");
        history.EnsureSuccessStatusCode();

        profile.CountryCode = enabled;
        await db.SaveChangesAsync();
        using var allowed = await member.GetAsync("/api/member/planning-suggestions");
        allowed.EnsureSuccessStatusCode();
    }
}
