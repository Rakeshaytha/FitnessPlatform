using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class AdminCatalogIntegrationTests
{
    [Fact]
    public async Task Catalogs_RequireAdminAndFindAssignablePlansAndMemberProfiles()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var anonymous = WorkoutSessionTestData.CreateClient(factory);
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var administrator = await WorkoutSessionTestData.CreateAdminAsync(factory);

        foreach (var route in new[] { "/api/admin/members", "/api/admin/workout-plans" })
        {
            using var unauthorized = await anonymous.GetAsync(route);
            using var forbidden = await member.GetAsync(route);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        await WorkoutSessionTestData.AuthenticateAsync(admin, administrator.Email);
        var equipment = $"Filter equipment {Guid.NewGuid():N}";
        using var draftExercise = await admin.PostAsJsonAsync("/api/exercises", new SaveExerciseRequest
        {
            Code = $"FILTER_{Guid.NewGuid():N}", Name = "Filter option exercise",
            Description = "Exercise filter option test", Instructions = "Test instructions",
            MuscleGroup = "Chest", Equipment = equipment, DifficultyLevel = "Beginner",
            TrainingLocation = "Gym"
        });
        Assert.Equal(HttpStatusCode.Created, draftExercise.StatusCode);

        var exercise = await draftExercise.Content.ReadFromJsonAsync<ExerciseResponse>();
        Assert.NotNull(exercise);
        using var exerciseSubmitted = await admin.PostAsync($"/api/exercises/{exercise.Id}/submit-review", null);
        Assert.Equal(HttpStatusCode.OK, exerciseSubmitted.StatusCode);
        var audit = await admin.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>(
            $"/api/exercises/{exercise.Id}/audit-history");
        Assert.NotNull(audit);
        Assert.Equal(administrator.Email, Assert.Single(audit["history"]!.AsArray())!["performedByEmail"]!.GetValue<string>(), ignoreCase: true);

        var adminOptions = await admin.GetFromJsonAsync<ExerciseFilterOptions>("/api/exercises/filter-options");
        var memberOptions = await member.GetFromJsonAsync<ExerciseFilterOptions>("/api/exercise-library/filter-options");
        Assert.NotNull(adminOptions);
        Assert.NotNull(memberOptions);
        Assert.Contains(equipment, adminOptions.Equipment);
        Assert.DoesNotContain(equipment, memberOptions.Equipment);
        Assert.NotEmpty(memberOptions.MuscleGroups);
        Assert.NotEmpty(memberOptions.Equipment);
        Assert.NotEmpty(memberOptions.DifficultyLevels);
        Assert.NotEmpty(memberOptions.TrainingLocations);
        using var forbiddenOptions = await member.GetAsync("/api/exercises/filter-options");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenOptions.StatusCode);

        var directory = await admin.GetFromJsonAsync<AdminCatalogPage<AdminMemberListItem>>(
            $"/api/admin/members?search={Uri.EscapeDataString(fixture.Member.Email)}");
        Assert.NotNull(directory);
        Assert.Equal(fixture.Member.ProfileId, Assert.Single(directory.Items).ProfileId);
        Assert.False(directory.HasNextPage);

        var assignment = await admin.GetFromJsonAsync<MemberWorkoutPlanAssignmentResponse>(
            $"/api/admin/members/{fixture.Member.ProfileId}/workout-plans/active");
        Assert.NotNull(assignment);
        var plan = await admin.GetFromJsonAsync<WorkoutPlanDetailResponse>(
            $"/api/admin/workout-plans/{assignment.WorkoutPlanId}");
        Assert.NotNull(plan);

        var name = "Admin catalog draft " + Guid.NewGuid().ToString("N");
        using var draft = await admin.PostAsJsonAsync("/api/admin/workout-plans", new CreateWorkoutPlanRequest
        {
            Name = name, Description = "Catalog test", GoalCode = "WEIGHT_LOSS",
            ExperienceLevel = "Beginner", TrainingLocation = "Gym", DaysPerWeek = 3, DurationWeeks = 4
        });
        Assert.Equal(HttpStatusCode.Created, draft.StatusCode);

        var all = await admin.GetFromJsonAsync<AdminCatalogPage<AdminWorkoutPlanListItem>>(
            $"/api/admin/workout-plans?search={Uri.EscapeDataString(name)}");
        var filtered = await admin.GetFromJsonAsync<AdminCatalogPage<AdminWorkoutPlanListItem>>(
            $"/api/admin/workout-plans?assignableOnly=true&search={Uri.EscapeDataString(name)}");
        var eligible = await admin.GetFromJsonAsync<AdminCatalogPage<AdminWorkoutPlanListItem>>(
            $"/api/admin/workout-plans?assignableOnly=true&search={Uri.EscapeDataString(plan.Name)}");
        Assert.NotNull(all);
        Assert.NotNull(filtered);
        Assert.NotNull(eligible);
        Assert.Equal("Draft", Assert.Single(all.Items).ReviewStatus);
        Assert.Empty(filtered.Items);
        Assert.Contains(eligible.Items, x => x.Id == plan.Id);

        var draftId = Assert.Single(all.Items).Id;
        var dayPath = $"/api/admin/workout-plans/{draftId}/days";
        var day = new CreateWorkoutPlanDayRequest { DayNumber = 1, Name = "Training day", Exercises = [] };
        using var emptyDay = await admin.PostAsJsonAsync(dayPath, day);
        Assert.Equal(HttpStatusCode.BadRequest, emptyDay.StatusCode);

        day.Exercises.Add(new AddWorkoutPlanExerciseRequest
        {
            ExerciseId = Guid.NewGuid(), ExerciseOrder = 1, Sets = 3, Reps = 8, RestSeconds = 60
        });
        using var invalidExercise = await admin.PostAsJsonAsync(dayPath, day);
        Assert.Equal(HttpStatusCode.BadRequest, invalidExercise.StatusCode);

        var unchanged = await admin.GetFromJsonAsync<WorkoutPlanDetailResponse>($"/api/admin/workout-plans/{draftId}");
        Assert.NotNull(unchanged);
        Assert.Empty(unchanged.Days);

        var approvedExercise = plan.Days.SelectMany(x => x.Exercises).First().ExerciseId;
        day.Exercises[0].ExerciseId = approvedExercise;
        var draftPath = $"/api/admin/workout-plans/{draftId}";
        using var deactivated = await admin.PatchAsync($"{draftPath}/deactivate", null);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        using var blockedActivation = await admin.PatchAsync($"{draftPath}/activate", null);
        Assert.Equal(HttpStatusCode.Conflict, blockedActivation.StatusCode);

        using var createdDay = await admin.PostAsJsonAsync(dayPath, day);
        Assert.Equal(HttpStatusCode.Created, createdDay.StatusCode);

        using var activation = await admin.PatchAsync($"{draftPath}/activate", null);
        Assert.Equal(HttpStatusCode.OK, activation.StatusCode);

        using var restDay = await admin.PostAsJsonAsync(dayPath, new CreateWorkoutPlanDayRequest
        {
            DayNumber = 2, Name = "Rest day", IsRestDay = true, Exercises = []
        });
        Assert.Equal(HttpStatusCode.Created, restDay.StatusCode);

        var saved = await admin.GetFromJsonAsync<WorkoutPlanDetailResponse>($"/api/admin/workout-plans/{draftId}");
        Assert.NotNull(saved);
        Assert.Equal(approvedExercise, Assert.Single(Assert.Single(saved.Days, x => x.DayNumber == 1).Exercises).ExerciseId);
        Assert.Empty(Assert.Single(saved.Days, x => x.IsRestDay).Exercises);

        var completeName = "Complete plan " + Guid.NewGuid().ToString("N");
        var complete = new CreateWorkoutPlanRequest
        {
            Name = completeName, GoalCode = "WEIGHT_LOSS", ExperienceLevel = "Beginner",
            TrainingLocation = "Gym", DaysPerWeek = 1, DurationWeeks = 4, Days = []
        };
        using var emptyPlan = await admin.PostAsJsonAsync("/api/admin/workout-plans", complete);
        Assert.Equal(HttpStatusCode.BadRequest, emptyPlan.StatusCode);
        complete.Days.Add(new CreateWorkoutPlanDayRequest { DayNumber = 1, Name = "Empty training day", Exercises = [] });
        using var incompletePlan = await admin.PostAsJsonAsync("/api/admin/workout-plans", complete);
        Assert.Equal(HttpStatusCode.BadRequest, incompletePlan.StatusCode);
        var noPartial = await admin.GetFromJsonAsync<AdminCatalogPage<AdminWorkoutPlanListItem>>(
            $"/api/admin/workout-plans?search={Uri.EscapeDataString(completeName)}");
        Assert.NotNull(noPartial);
        Assert.Empty(noPartial.Items);

        complete.Days[0].Exercises = day.Exercises;
        using var createdPlan = await admin.PostAsJsonAsync("/api/admin/workout-plans", complete);
        Assert.Equal(HttpStatusCode.Created, createdPlan.StatusCode);
        var ready = await createdPlan.Content.ReadFromJsonAsync<WorkoutPlanResponse>();
        Assert.NotNull(ready);
        Assert.Equal("Draft", ready.ReviewStatus);
        var completeDetail = await admin.GetFromJsonAsync<WorkoutPlanDetailResponse>($"/api/admin/workout-plans/{ready.Id}");
        Assert.NotNull(completeDetail);
        Assert.Equal(approvedExercise, Assert.Single(Assert.Single(completeDetail.Days).Exercises).ExerciseId);
        using var submitted = await admin.PostAsync($"/api/admin/workout-plans/{ready.Id}/submit-for-review", null);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        var pending = await admin.GetFromJsonAsync<AdminCatalogPage<AdminWorkoutPlanListItem>>(
            $"/api/admin/workout-plans?pendingApprovalOnly=true&search={Uri.EscapeDataString(completeName)}");
        Assert.NotNull(pending);
        Assert.Contains(pending.Items, item => item.Id == ready.Id);
        Assert.All(pending.Items, item =>
        {
            Assert.True(item.IsActive && item.IsLatestVersion);
            Assert.Equal("In Review", item.ReviewStatus);
        });

        using var missingComment = await admin.PutAsJsonAsync(
            $"/api/exercises/{exercise.Id}/request-correction", new ReviewCommentRequest(" "));
        Assert.Equal(HttpStatusCode.BadRequest, missingComment.StatusCode);
        using var exerciseCorrection = await admin.PutAsJsonAsync(
            $"/api/exercises/{exercise.Id}/request-correction", new ReviewCommentRequest("Clarify the setup."));
        Assert.Equal(HttpStatusCode.OK, exerciseCorrection.StatusCode);
        var correctedExercise = await admin.GetFromJsonAsync<ExerciseResponse>($"/api/exercises/{exercise.Id}");
        Assert.Equal("Draft", correctedExercise?.ReviewStatus);
        using var exerciseResubmitted = await admin.PostAsync($"/api/exercises/{exercise.Id}/submit-review", null);
        Assert.Equal(HttpStatusCode.OK, exerciseResubmitted.StatusCode);
        using var exerciseRejected = await admin.PutAsJsonAsync(
            $"/api/exercises/{exercise.Id}/reject", new ReviewCommentRequest("Exercise is out of scope."));
        Assert.Equal(HttpStatusCode.OK, exerciseRejected.StatusCode);
        var reviewedAudit = await admin.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>(
            $"/api/exercises/{exercise.Id}/audit-history");
        Assert.Contains(reviewedAudit!["history"]!.AsArray(),
            entry => entry!["comment"]?.GetValue<string>() == "Clarify the setup.");
        Assert.Contains(reviewedAudit["history"]!.AsArray(),
            entry => entry!["comment"]?.GetValue<string>() == "Exercise is out of scope.");

        using var planCorrection = await admin.PostAsJsonAsync(
            $"/api/admin/workout-plans/{ready.Id}/request-correction", new ReviewCommentRequest("Check the exercise order."));
        Assert.Equal(HttpStatusCode.OK, planCorrection.StatusCode);
        var correctedPlan = await admin.GetFromJsonAsync<WorkoutPlanDetailResponse>(
            $"/api/admin/workout-plans/{ready.Id}");
        Assert.Equal("Draft", correctedPlan?.ReviewStatus);
        Assert.Equal("Check the exercise order.", correctedPlan?.ReviewComment);
        using var planResubmitted = await admin.PostAsync(
            $"/api/admin/workout-plans/{ready.Id}/submit-for-review", null);
        Assert.Equal(HttpStatusCode.OK, planResubmitted.StatusCode);
        using var planApproved = await admin.PostAsJsonAsync(
            $"/api/admin/workout-plans/{ready.Id}/approve", new ReviewCommentRequest("Ready to assign."));
        Assert.Equal(HttpStatusCode.OK, planApproved.StatusCode);
        var approvedPlan = await admin.GetFromJsonAsync<WorkoutPlanDetailResponse>(
            $"/api/admin/workout-plans/{ready.Id}");
        Assert.Equal("Approved", approvedPlan?.ReviewStatus);
        Assert.Equal("Ready to assign.", approvedPlan?.ReviewComment);
    }
}
