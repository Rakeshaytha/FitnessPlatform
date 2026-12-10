using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class AccountDeletionIntegrationTests
{
    [Fact]
    public async Task ConfirmingDeletionRevokesExistingAccessAndAllowsPrivateReferenceTracking()
    {
        using var factory = WorkoutSessionTestData.CreateFactory(DateTimeOffset.UtcNow);
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        using var signedOut = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var account = fixture.Member;
        var workout = await WorkoutSessionExecutionTestData.StartAsync(member, fixture);
        var unrelated = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(member, account.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, unrelated.Email);
        const string route = "/api/member/privacy/deletion";
        const string tracking = "/api/privacy/deletion/status";
        const string queue = "/api/admin/privacy/deletion-requests";
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        using var officer = WorkoutSessionTestData.CreateClient(factory);
        var adminAccount = await WorkoutSessionTestData.CreateAdminAsync(factory);
        var officerAccount = await WorkoutSessionTestData.CreateUserAsync(factory, "PrivacyOfficer", createProfile: false);
        await WorkoutSessionTestData.AuthenticateAsync(admin, adminAccount.Email);
        await WorkoutSessionTestData.AuthenticateAsync(officer, officerAccount.Email);
        using var adminDenied = await admin.GetAsync(queue);
        Assert.Equal(HttpStatusCode.Forbidden, adminDenied.StatusCode);
        using var memberDenied = await member.GetAsync(queue);
        Assert.Equal(HttpStatusCode.Forbidden, memberDenied.StatusCode);
        using var signedOutDenied = await signedOut.GetAsync(queue);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOutDenied.StatusCode);

        using var pending = await member.PostAsync(route + "/request", null);
        pending.EnsureSuccessStatusCode();
        var request = await pending.Content.ReadFromJsonAsync<AccountDeletionStatus>();
        Assert.NotNull(request);
        Assert.Equal("Awaiting confirmation", request.Status);
        using var duplicate = await member.PostAsync(route + "/request", null);
        Assert.Equal(request.Reference, (await duplicate.Content.ReadFromJsonAsync<AccountDeletionStatus>())?.Reference);
        var pendingQueue = await ReadQueueAsync(officer, queue);
        Assert.DoesNotContain(pendingQueue, item => item.Reference == request.Reference);
        using var notConfirmed = await signedOut.PostAsJsonAsync(tracking, new AccountDeletionLookup(request.Reference));
        Assert.Equal(HttpStatusCode.NotFound, notConfirmed.StatusCode);
        using var invalid = await member.PostAsJsonAsync(route + "/confirm", new AccountDeletionConfirmation(request.Reference, "NO"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var confirmation = new AccountDeletionConfirmation(request.Reference, "DELETE");
        using var unrelatedConfirmation = await other.PostAsJsonAsync(route + "/confirm", confirmation);
        Assert.Equal(HttpStatusCode.NotFound, unrelatedConfirmation.StatusCode);
        using var support = await member.PostAsJsonAsync("/api/member/support",
            new CreateSupportRequest("General", "A synthetic request for erasure verification."));
        support.EnsureSuccessStatusCode();
        var ticket = await support.Content.ReadFromJsonAsync<MemberSupportRequest>();
        Assert.NotNull(ticket);
        using var confirmed = await member.PostAsJsonAsync(route + "/confirm", confirmation);
        confirmed.EnsureSuccessStatusCode();
        Assert.Equal("Pending data removal", (await confirmed.Content.ReadFromJsonAsync<AccountDeletionStatus>())?.Status);
        using var revoked = await member.GetAsync("/api/member/privacy/export");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        using var unaffected = await other.GetAsync("/api/member/privacy/export");
        unaffected.EnsureSuccessStatusCode();
        using var result = await signedOut.PostAsJsonAsync(tracking, new AccountDeletionLookup(request.Reference));
        result.EnsureSuccessStatusCode();
        Assert.Equal("Pending data removal", (await result.Content.ReadFromJsonAsync<AccountDeletionStatus>())?.Status);
        var confirmedQueue = await ReadQueueAsync(officer, queue);
        Assert.Contains(confirmedQueue, item => item.Reference == request.Reference);
        Assert.Contains(await ReadQueueAsync(officer, queue + "?stage=application"), item => item.Reference == request.Reference);
        Assert.DoesNotContain(await ReadQueueAsync(officer, queue + "?stage=follow-up"), item => item.Reference == request.Reference);
        var erasePath = $"{queue}/{request.Reference}/erase";
        var completePath = $"{queue}/{request.Reference}/complete";
        var completion = new AccountDeletionCompletion(request.Reference, "COMPLETE", ProcessorsVerified: true, BackupsVerified: true);
        using var early = await officer.PostAsJsonAsync(completePath, completion);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        using var unauthorizedCompletion = await admin.PostAsJsonAsync(completePath, completion);
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedCompletion.StatusCode);
        var erase = new AccountDeletionConfirmation(request.Reference, "ERASE");
        using var denied = await admin.PostAsJsonAsync(erasePath, erase);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var badPhrase = await officer.PostAsJsonAsync(erasePath, erase with { Confirmation = "" });
        Assert.Equal(HttpStatusCode.BadRequest, badPhrase.StatusCode);
        using var erased = await officer.PostAsJsonAsync(erasePath, erase);
        erased.EnsureSuccessStatusCode();
        var erasedStatus = await erased.Content.ReadFromJsonAsync<AccountDeletionStatus>();
        Assert.NotNull(erasedStatus?.ApplicationErasedAtUtc);
        Assert.DoesNotContain(await ReadQueueAsync(officer, queue + "?stage=application"), item => item.Reference == request.Reference);
        Assert.Contains(await ReadQueueAsync(officer, queue + "?stage=follow-up"), item => item.Reference == request.Reference);
        using var retry = await officer.PostAsJsonAsync(erasePath, erase);
        retry.EnsureSuccessStatusCode();
        Assert.Equal(erasedStatus, await retry.Content.ReadFromJsonAsync<AccountDeletionStatus>());

        using var processorsMissing = await officer.PostAsJsonAsync(completePath, completion with { ProcessorsVerified = false });
        Assert.Equal(HttpStatusCode.BadRequest, processorsMissing.StatusCode);
        using var backupsMissing = await officer.PostAsJsonAsync(completePath, completion with { BackupsVerified = false });
        Assert.Equal(HttpStatusCode.BadRequest, backupsMissing.StatusCode);
        using var completed = await officer.PostAsJsonAsync(completePath, completion);
        completed.EnsureSuccessStatusCode();
        var completionStatus = await completed.Content.ReadFromJsonAsync<AccountDeletionStatus>();
        Assert.NotNull(completionStatus?.CompletedAtUtc);
        using var completionRetry = await officer.PostAsJsonAsync(completePath, completion);
        Assert.Equal(completionStatus, await completionRetry.Content.ReadFromJsonAsync<AccountDeletionStatus>());
        Assert.DoesNotContain(await ReadQueueAsync(officer, queue + "?stage=follow-up"), item => item.Reference == request.Reference);
        Assert.Contains(await ReadQueueAsync(officer, queue + "?stage=completed"), item => item.Reference == request.Reference);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
        Assert.False(await db.Users.AnyAsync(item => item.Id == account.UserId));
        Assert.False(await db.Set<AppPreference>().AnyAsync(item =>
            item.OwnerId == account.UserId && item.Category == "support-" + ticket.Reference.ToString("N")));
        Assert.False(await db.UserProfiles.AnyAsync(item => item.Id == account.ProfileId));
        Assert.False(await db.WorkoutSessions.AnyAsync(item => item.Id == workout.Session.Id));
        Assert.False(await db.WorkoutSessionExercises.AnyAsync(item => item.WorkoutSessionId == workout.Session.Id));
        Assert.True(await db.WorkoutPlans.AnyAsync(item => item.Id == fixture.Plan.PlanId));
        Assert.True(await db.Users.AnyAsync(item => item.Id == unrelated.UserId));
        var ledger = await db.Set<AccountDeletionRequest>().SingleAsync(item => item.Reference == request.Reference);
        Assert.Equal(officerAccount.UserId, ledger.ApplicationErasedBy);
        using var releasedStatus = await signedOut.PostAsJsonAsync(tracking, new AccountDeletionLookup(request.Reference));
        Assert.Equal(completionStatus, await releasedStatus.Content.ReadFromJsonAsync<AccountDeletionStatus>());
    }

    private static async Task<IReadOnlyList<AccountDeletionStatus>> ReadQueueAsync(HttpClient officer, string route)
    {
        var delimiter = route.Contains('?') ? "&" : "?";
        var requests = new List<AccountDeletionStatus>();
        for (var page = 1; ; page++)
        {
            using var response = await officer.GetAsync($"{route}{delimiter}page={page}");
            response.EnsureSuccessStatusCode();
            Assert.True(response.Headers.CacheControl?.NoStore);
            var result = await response.Content.ReadFromJsonAsync<AccountDeletionQueuePage>();
            Assert.NotNull(result);
            requests.AddRange(result.Requests);
            if (!result.HasNextPage) return requests;
        }
    }
}
