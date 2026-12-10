using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;
using System.Text.Json;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class MemberPrivacyIntegrationTests
{
    [Fact]
    public async Task ExportRequiresSignInAndIncludesOnlyTheMembersRecords()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var anonymous = WorkoutSessionTestData.CreateClient(factory);
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var first = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var second = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, other);
        var own = await WorkoutSessionExecutionTestData.StartAsync(member, first);
        var unrelated = await WorkoutSessionExecutionTestData.StartAsync(other, second);

        const string path = "/api/member/privacy/export";
        using var unauthorized = await anonymous.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var response = await member.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = data.RootElement;
        var account = root.GetProperty("account");
        Assert.Equal(first.Member.Email, account.GetProperty("email").GetString());
        Assert.False(account.TryGetProperty("passwordHash", out _));
        Assert.False(account.TryGetProperty("securityStamp", out _));
        var workouts = root.GetProperty("workouts").EnumerateArray().ToArray();
        Assert.DoesNotContain(workouts, item => item.GetProperty("id").GetGuid() == unrelated.Session.Id);
        Assert.Equal(own.Session.Id, Assert.Single(workouts).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task OptionalAnalyticsDefaultsOffAndCanBeWithdrawnWithoutAffectingOtherMembers()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var first = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var second = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(member, first.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, second.Email);
        const string path = "/api/member/privacy/preferences";
        const string events = "/api/member/privacy/product-milestones";
        const string exportPath = "/api/member/privacy/export";
        var planStarted = new RecordProductMilestone("plan-started", "ios");
        using var optedOutEvent = await member.PostAsJsonAsync(events, planStarted);
        Assert.Equal(HttpStatusCode.NoContent, optedOutEvent.StatusCode);
        using var optedOutExport = await member.GetFromJsonAsync<JsonDocument>(exportPath);
        Assert.Empty(optedOutExport!.RootElement.GetProperty("productMilestones").EnumerateArray());

        var initial = await member.GetFromJsonAsync<MemberPrivacyPreferences>(path);
        Assert.NotNull(initial);
        Assert.False(initial.ProductAnalyticsAllowed);
        Assert.Null(initial.UpdatedAtUtc);
        using var implicitChoice = await member.PutAsJsonAsync(path, new UpdateMemberPrivacyPreferences(null));
        Assert.Equal(HttpStatusCode.BadRequest, implicitChoice.StatusCode);

        using var consent = await member.PutAsJsonAsync(path, new UpdateMemberPrivacyPreferences(true));
        consent.EnsureSuccessStatusCode();
        var current = await member.GetFromJsonAsync<MemberPrivacyPreferences>(path);
        Assert.True(current?.ProductAnalyticsAllowed);
        Assert.NotNull(current?.UpdatedAtUtc);
        Assert.False((await other.GetFromJsonAsync<MemberPrivacyPreferences>(path))!.ProductAnalyticsAllowed);
        using var invalid = await member.PostAsJsonAsync(events, planStarted with { Platform = "web" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var recorded = await member.PostAsJsonAsync(events, planStarted);
        Assert.Equal(HttpStatusCode.NoContent, recorded.StatusCode);
        using var repeated = await member.PostAsJsonAsync(events, planStarted with { Platform = "android" });
        Assert.Equal(HttpStatusCode.NoContent, repeated.StatusCode);
        using var export = await member.GetFromJsonAsync<JsonDocument>(exportPath);
        var milestone = Assert.Single(export!.RootElement.GetProperty("productMilestones").EnumerateArray());
        Assert.Equal("ios", milestone.GetProperty("platform").GetString());
        using var otherExport = await other.GetFromJsonAsync<JsonDocument>(exportPath);
        Assert.Empty(otherExport!.RootElement.GetProperty("productMilestones").EnumerateArray());
        Assert.True(export!.RootElement.GetProperty("privacyPreferences").GetProperty("productAnalyticsAllowed").GetBoolean());

        using var withdrawal = await member.PutAsJsonAsync(path, new UpdateMemberPrivacyPreferences(false));
        withdrawal.EnsureSuccessStatusCode();
        using var blockedEvent = await member.PostAsJsonAsync(events, new RecordProductMilestone("first-workout-logged", "android"));
        Assert.Equal(HttpStatusCode.NoContent, blockedEvent.StatusCode);
        using var afterWithdrawal = await member.GetFromJsonAsync<JsonDocument>(exportPath);
        Assert.Single(afterWithdrawal!.RootElement.GetProperty("productMilestones").EnumerateArray());
        Assert.False((await member.GetFromJsonAsync<MemberPrivacyPreferences>(path))!.ProductAnalyticsAllowed);
    }
}
