using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class MasterOptionsIntegrationTests
{
    [Fact]
    public async Task AdministratorsManageOptionsAndMembersSeeActiveValues()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        var memberUser = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var adminUser = await WorkoutSessionTestData.CreateAdminAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(member, memberUser.Email);
        await WorkoutSessionTestData.AuthenticateAsync(admin, adminUser.Email);

        const string route = "/api/v1/master-options";
        var code = $"test-{Guid.NewGuid():N}";
        var input = new SaveMasterOptionRequest(code, 100, true);
        var seeded = await member.GetFromJsonAsync<List<MasterOptionResponse>>(route);
        Assert.Contains(seeded!, option => option.Category == "diet-type" && option.Code == "vegetarian");
        using var forbidden = await member.PutAsJsonAsync($"{route}/cuisine/{code}", input);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var saved = await admin.PutAsJsonAsync($"{route}/cuisine/{code}", input);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        var active = await member.GetFromJsonAsync<List<MasterOptionResponse>>(route);
        Assert.Contains(active!, option => option.Category == "cuisine" && option.Code == code);

        using var retired = await admin.PutAsJsonAsync($"{route}/cuisine/{code}", input with { IsActive = false });
        Assert.Equal(HttpStatusCode.NoContent, retired.StatusCode);
        var visible = await member.GetFromJsonAsync<List<MasterOptionResponse>>(route);
        Assert.DoesNotContain(visible!, option => option.Code == code);
        var all = await admin.GetFromJsonAsync<List<MasterOptionResponse>>($"{route}/all");
        Assert.Contains(all!, option => option.Code == code && !option.IsActive);
    }
}
