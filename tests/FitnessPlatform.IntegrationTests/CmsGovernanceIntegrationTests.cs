using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Authentication;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FitnessPlatform.IntegrationTests;

public sealed class CmsGovernanceIntegrationTests
{
    private sealed class StrictGovernanceFactory : FitnessPlatformWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Cms:RequireIndependentReviewer", "true");
        }
    }

    [Fact]
    public async Task ExerciseApprovalRequiresIndependentReviewerAndSupportsAuditedEmergencyDisable()
    {
        using var factory = new StrictGovernanceFactory();
        await TestIdentitySeeder.SeedAsync(factory.Services);
        var reviewerEmail = $"reviewer-{Guid.NewGuid():N}@fitnessplatform.local";
        await CreateAdminAsync(factory.Services, reviewerEmail);

        using var editor = await CreateAuthenticatedClientAsync(factory, TestIdentitySeeder.AdminEmail);
        using var reviewer = await CreateAuthenticatedClientAsync(factory, reviewerEmail);
        using var member = await CreateAuthenticatedClientAsync(factory, TestIdentitySeeder.Member1Email);

        using var create = await editor.PostAsJsonAsync("/api/exercises", new SaveExerciseRequest
        {
            Name = $"Gov Pushup {Guid.NewGuid():N}",
            Description = "Bodyweight push-up for dual review test.",
            MuscleGroup = "Chest",
            Equipment = "Bodyweight",
            DifficultyLevel = "Beginner",
            TrainingLocation = "Home",
            Instructions = "Keep a neutral spine and lower with control."
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var exercise = (await create.Content.ReadFromJsonAsync<ExerciseResponse>())!;

        using var submit = await editor.PostAsync($"/api/exercises/{exercise.Id}/submit-review", null);
        submit.EnsureSuccessStatusCode();

        // Same admin cannot self-approve individually or in bulk.
        using var selfApprove = await editor.PutAsJsonAsync($"/api/exercises/{exercise.Id}/approve", new ReviewCommentRequest("Self"));
        Assert.Equal(HttpStatusCode.Conflict, selfApprove.StatusCode);

        using var selfBulk = await editor.PutAsJsonAsync("/api/exercises/bulk/approve", new BulkExerciseReviewRequest
        {
            ExerciseIds = [exercise.Id],
            Comment = "Self bulk"
        });
        Assert.Equal(HttpStatusCode.Conflict, selfBulk.StatusCode);

        // Separate reviewer approves cleanly.
        using var peerApprove = await reviewer.PutAsJsonAsync($"/api/exercises/{exercise.Id}/approve", new ReviewCommentRequest("Verified by independent reviewer."));
        peerApprove.EnsureSuccessStatusCode();

        // Emergency disable requires incident reference and reason.
        using var invalidDisable = await reviewer.PostAsJsonAsync($"/api/exercises/{exercise.Id}/emergency-disable",
            new EmergencyDisableRequest("X", "bad"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidDisable.StatusCode);

        // Valid emergency disable removes exercise immediately and records immutable audit.
        using var disable = await reviewer.PostAsJsonAsync($"/api/exercises/{exercise.Id}/emergency-disable",
            new EmergencyDisableRequest("INC-2026-101", "Form cue flagged during safety review."));
        disable.EnsureSuccessStatusCode();

        using var repeatDisable = await reviewer.PostAsJsonAsync($"/api/exercises/{exercise.Id}/emergency-disable",
            new EmergencyDisableRequest("INC-2026-101", "Duplicate emergency disable."));
        Assert.Equal(HttpStatusCode.Conflict, repeatDisable.StatusCode);

        var library = await member.GetFromJsonAsync<List<ExerciseResponse>>($"/api/exercise-library?search={Uri.EscapeDataString(exercise.Name)}");
        Assert.DoesNotContain(library!, item => item.Id == exercise.Id);

        var auditPayload = await reviewer.GetFromJsonAsync<ExerciseAuditHistoryEnvelope>($"/api/exercises/{exercise.Id}/audit-history");
        Assert.NotNull(auditPayload);
        Assert.Contains(auditPayload.History, entry => entry.Action == "EmergencyDisable" &&
            entry.NewStatus == "Disabled" &&
            entry.Comment is not null &&
            entry.Comment.Contains("INC-2026-101", StringComparison.Ordinal));
    }

    private sealed record ExerciseAuditHistoryEnvelope(Guid ExerciseId, int TotalRecords, List<ExerciseReviewAuditResponse> History);

    [Fact]
    public async Task WorkoutPlanApprovalRequiresIndependentReviewerAndSupportsAuditedEmergencyDisable()
    {
        using var factory = new StrictGovernanceFactory();
        await TestIdentitySeeder.SeedAsync(factory.Services);
        var reviewerEmail = $"plan-reviewer-{Guid.NewGuid():N}@fitnessplatform.local";
        await CreateAdminAsync(factory.Services, reviewerEmail);

        using var editor = await CreateAuthenticatedClientAsync(factory, TestIdentitySeeder.AdminEmail);
        using var reviewer = await CreateAuthenticatedClientAsync(factory, reviewerEmail);

        // Create and peer-approve an exercise for the plan day.
        using var createEx = await editor.PostAsJsonAsync("/api/exercises", new SaveExerciseRequest
        {
            Name = $"Plan Ex {Guid.NewGuid():N}",
            Description = "Exercise for workout plan dual review test.",
            MuscleGroup = "Legs",
            Equipment = "Bodyweight",
            DifficultyLevel = "Beginner",
            TrainingLocation = "Home",
            Instructions = "Squat to comfortable depth."
        });
        createEx.EnsureSuccessStatusCode();
        var exercise = (await createEx.Content.ReadFromJsonAsync<ExerciseResponse>())!;
        (await editor.PostAsync($"/api/exercises/{exercise.Id}/submit-review", null)).EnsureSuccessStatusCode();
        (await reviewer.PutAsJsonAsync($"/api/exercises/{exercise.Id}/approve", new ReviewCommentRequest("OK"))).EnsureSuccessStatusCode();

        using var createPlan = await editor.PostAsJsonAsync("/api/admin/workout-plans", new CreateWorkoutPlanRequest
        {
            Name = $"Gov Plan {Guid.NewGuid():N}",
            Description = "Plan for dual review and emergency disable test.",
            GoalCode = "FAT_LOSS",
            ExperienceLevel = "Beginner",
            TrainingLocation = "Home",
            DaysPerWeek = 3,
            DurationWeeks = 4
        });
        Assert.Equal(HttpStatusCode.Created, createPlan.StatusCode);
        var plan = (await createPlan.Content.ReadFromJsonAsync<WorkoutPlanResponse>())!;

        using var addDay = await editor.PostAsJsonAsync($"/api/admin/workout-plans/{plan.Id}/days", new CreateWorkoutPlanDayRequest
        {
            DayNumber = 1,
            Name = "Day 1",
            IsRestDay = false
        });
        addDay.EnsureSuccessStatusCode();
        var day = (await addDay.Content.ReadFromJsonAsync<WorkoutPlanDayResponse>())!;

        using var addExercise = await editor.PostAsJsonAsync($"/api/admin/workout-plans/{plan.Id}/days/{day.Id}/exercises", new AddWorkoutPlanExerciseRequest
        {
            ExerciseId = exercise.Id,
            ExerciseOrder = 1,
            Sets = 3,
            Reps = 10,
            RestSeconds = 60
        });
        addExercise.EnsureSuccessStatusCode();

        using var submitPlan = await editor.PostAsync($"/api/admin/workout-plans/{plan.Id}/submit-for-review", null);
        submitPlan.EnsureSuccessStatusCode();

        // Same admin cannot self-approve the submitted workout plan.
        using var selfApprove = await editor.PostAsJsonAsync($"/api/admin/workout-plans/{plan.Id}/approve", new ReviewCommentRequest("Self"));
        Assert.Equal(HttpStatusCode.Conflict, selfApprove.StatusCode);

        // Separate reviewer approves cleanly.
        using var peerApprove = await reviewer.PostAsJsonAsync($"/api/admin/workout-plans/{plan.Id}/approve", new ReviewCommentRequest("Reviewed by second admin."));
        peerApprove.EnsureSuccessStatusCode();

        // Emergency disable with incident entry.
        using var disable = await reviewer.PostAsJsonAsync($"/api/admin/workout-plans/{plan.Id}/emergency-disable",
            new EmergencyDisableRequest("INC-2026-202", "Safety advisory triggered immediate pullback."));
        disable.EnsureSuccessStatusCode();

        var audits = await reviewer.GetFromJsonAsync<List<ContentGovernanceAuditEntry>>($"/api/admin/workout-plans/{plan.Id}/audit-history");
        Assert.NotNull(audits);
        Assert.Contains(audits, a => a.Action == "Submit");
        Assert.Contains(audits, a => a.Action == "Approve");
        Assert.Contains(audits, a => a.Action == "EmergencyDisable" && a.IncidentReference == "INC-2026-202");
    }

    private static async Task CreateAdminAsync(IServiceProvider services, string email)
    {
        using var scope = services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            IsActive = true
        };
        var created = await userManager.CreateAsync(user, TestIdentitySeeder.TestPassword);
        Assert.True(created.Succeeded);
        var roled = await userManager.AddToRoleAsync(user, "Admin");
        Assert.True(roled.Succeeded);
    }

    private static async Task<HttpClient> CreateAuthenticatedClientAsync(FitnessPlatformWebApplicationFactory factory, string email)
    {
        var client = factory.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = email,
            Password = TestIdentitySeeder.TestPassword
        });
        login.EnsureSuccessStatusCode();
        var payload = (await login.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", payload.AccessToken);
        return client;
    }
}
