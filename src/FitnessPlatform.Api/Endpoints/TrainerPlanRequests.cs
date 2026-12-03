using System.Net.Mail;
using System.Security.Claims;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class TrainerPlanRequests
{
    internal const string RateLimitPolicy = "trainer-plan-request";

    internal static async Task<IResult> SendAsync(Guid trainerId, TrainerPlanRequest request, ClaimsPrincipal member,
        FitnessPlatformDbContext db, IConfiguration configuration, AccountEmail email, CancellationToken ct)
    {
        if (!Guid.TryParse(member.FindFirstValue("sub"), out var userId))
            return Results.Unauthorized();

        var goal = request.Goal?.Trim();
        if (string.IsNullOrEmpty(goal) || goal.Length > 500)
            return Results.BadRequest(new { Error = "Enter your training goals in 500 characters or fewer." });

        if (request.TrainingDays is < 1 or > 7 ||
            request.Location is not ("Home" or "Gym" or "Hybrid" or "Outdoors") ||
            request.Equipment?.Length > 300)
            return Results.BadRequest(new { Error = "Choose a workout location, 1–7 training days, and up to 300 characters for equipment." });

        if (!await db.Set<TrainerListing>().AnyAsync(t => t.Id == trainerId && t.Available, ct))
            return Results.NotFound(new { Error = "This trainer is no longer available." });

        var address = await db.Users.Where(u => u.Id == userId && u.IsActive).Select(u => u.Email).SingleOrDefaultAsync(ct);
        if (!MailAddress.TryCreate(address, out var replyTo))
            return Results.BadRequest(new { Error = "Add a valid email address to your account before requesting a plan." });

        if (!MailAddress.TryCreate(configuration[$"TrainerNotifications:Recipients:{trainerId:D}"], out var recipient))
            return Results.Json(new { Error = "This trainer is not accepting requests through RepPath yet. Please choose another trainer." }, statusCode: 409);

        var details = $"Goals: {goal}\nTraining days per week: {request.TrainingDays}\nWorkout location: {request.Location}\nEquipment: {request.Equipment ?? "Not provided"}";
        if (request.ShareProfile)
        {
            var profile = await db.Set<UserProfile>().SingleOrDefaultAsync(p => p.UserId == userId, ct);
            if (profile is not null)
                details += $"\nHeight (cm): {profile.HeightCm}\nWeight (kg): {profile.WeightKg}\nAllergies: {profile.PlanningAllergies}\nInjuries: {profile.PlanningInjuries}";
        }

        return await email.SendTrainerRequestAsync(recipient, replyTo, details, ct)
            ? Results.NoContent()
            : Results.Json(new { Error = "The request could not be delivered. Please try again later." }, statusCode: 503);
    }
}
