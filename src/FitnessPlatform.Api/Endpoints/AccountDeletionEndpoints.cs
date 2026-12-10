using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static partial class AccountDeletionEndpoints
{
    public static void MapAccountDeletion(this IEndpointRouteBuilder app)
    {
        var member = app.MapGroup("/api/member/privacy/deletion")
            .RequireAuthorization(policy => policy.RequireRole("Member"));

        member.MapGet("", async (HttpContext http, FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!TryUser(http, out var userId)) return Results.Unauthorized();
            var request = await db.Set<AccountDeletionRequest>().AsNoTracking()
                .SingleOrDefaultAsync(item => item.UserId == userId, ct);
            return request is null ? Results.NoContent() : Results.Ok(Status(request));
        });

        member.MapPost("/request", async (HttpContext http, FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!TryUser(http, out var userId)) return Results.Unauthorized();
            if (!await db.Users.AnyAsync(user => user.Id == userId && user.IsActive && user.EmailConfirmed, ct))
                return Results.Conflict(new { Error = "Verify your email address before requesting account deletion." });
            var request = await db.Set<AccountDeletionRequest>().SingleOrDefaultAsync(item => item.UserId == userId, ct);
            if (request is null)
            {
                request = new AccountDeletionRequest { Reference = Guid.NewGuid(), UserId = userId, RequestedAtUtc = clock.GetUtcNow() };
                db.Add(request);
                await db.SaveChangesAsync(ct);
            }
            return Results.Ok(Status(request));
        }).AddEndpointFilter<SerializableTransactionFilter>();

        member.MapPost("/confirm", async (AccountDeletionConfirmation input, HttpContext http,
            FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!TryUser(http, out var userId)) return Results.Unauthorized();
            if (input.Confirmation != "DELETE")
                return Results.BadRequest(new { Error = "Type DELETE to confirm the request." });
            var now = clock.GetUtcNow();
            if (!long.TryParse(http.User.FindFirstValue("iat"), out var issued) ||
                issued < now.AddMinutes(-10).ToUnixTimeSeconds() || issued > now.AddMinutes(1).ToUnixTimeSeconds())
                return Results.Conflict(new { Error = "Sign out and sign in again before confirming account deletion." });

            var request = await db.Set<AccountDeletionRequest>()
                .SingleOrDefaultAsync(item => item.Reference == input.Reference && item.UserId == userId, ct);
            if (request is null) return Results.NotFound();
            var account = await db.Users.SingleOrDefaultAsync(user => user.Id == userId && user.IsActive && user.EmailConfirmed, ct);
            if (account is null) return Results.Unauthorized();

            request.ConfirmedAtUtc = now;
            account.IsActive = false;
            account.SecurityStamp = Guid.NewGuid().ToString("N");
            await db.SaveChangesAsync(ct);
            return Results.Ok(Status(request));
        }).AddEndpointFilter<SerializableTransactionFilter>();

        app.MapGet("/api/admin/privacy/deletion-requests", async (int? page, string? stage, HttpContext http,
            FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            const int pageSize = 25;
            var currentPage = page ?? 1;
            if (currentPage < 1 || currentPage > int.MaxValue / pageSize)
                return Results.BadRequest(new { Error = "Invalid page number." });

            var requests = db.Set<AccountDeletionRequest>().AsNoTracking()
                .Where(item => item.ConfirmedAtUtc != null);
            switch (stage)
            {
                case null:
                    break;
                case "application":
                    requests = requests.Where(item => item.ApplicationErasedAtUtc == null);
                    break;
                case "follow-up":
                    requests = requests.Where(item => item.ApplicationErasedAtUtc != null && item.CompletedAtUtc == null);
                    break;
                case "completed":
                    requests = requests.Where(item => item.CompletedAtUtc != null);
                    break;
                default:
                    return Results.BadRequest(new { Error = "Invalid deletion stage." });
            }

            var rows = await requests.OrderBy(item => item.ConfirmedAtUtc).ThenBy(item => item.Reference)
                .Skip((currentPage - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);
            return Results.Ok(new AccountDeletionQueuePage(currentPage, rows.Count > pageSize,
                rows.Take(pageSize).Select(Status).ToList()));
        }).RequireAuthorization(policy => policy.RequireRole("PrivacyOfficer"));

        app.MapPost("/api/admin/privacy/deletion-requests/{reference:guid}/erase", EraseApplicationDataAsync)
            .RequireAuthorization(policy => policy.RequireRole("PrivacyOfficer"))
            .AddEndpointFilter<SerializableTransactionFilter>();

        app.MapPost("/api/admin/privacy/deletion-requests/{reference:guid}/complete",
            async (Guid reference, AccountDeletionCompletion input, HttpContext http,
                FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                if (!TryUser(http, out var officerId)) return Results.Unauthorized();
                if (input.Reference != reference || input.Confirmation != "COMPLETE" || !input.ProcessorsVerified || !input.BackupsVerified)
                    return Results.BadRequest(new { Error = "Verify processor and backup removal and type COMPLETE." });

                var request = await db.Set<AccountDeletionRequest>()
                    .SingleOrDefaultAsync(item => item.Reference == reference && item.ConfirmedAtUtc != null, ct);
                if (request is null) return Results.NotFound();
                if (request.ApplicationErasedAtUtc is null)
                    return Results.Conflict(new { Error = "Remove RepPath data before recording completion." });
                if (request.CompletedAtUtc is null)
                {
                    request.CompletedAtUtc = clock.GetUtcNow();
                    request.CompletedBy = officerId;
                    await db.SaveChangesAsync(ct);
                }
                return Results.Ok(Status(request));
            }).RequireAuthorization(policy => policy.RequireRole("PrivacyOfficer"))
            .AddEndpointFilter<SerializableTransactionFilter>();

        app.MapPost("/api/privacy/deletion/status", async (AccountDeletionLookup input, HttpContext http,
            FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var request = await db.Set<AccountDeletionRequest>().AsNoTracking()
                .SingleOrDefaultAsync(item => item.Reference == input.Reference && item.ConfirmedAtUtc != null, ct);
            return request is null ? Results.NotFound() : Results.Ok(Status(request));
        }).RequireRateLimiting("privacy-deletion-status");
    }

    private static bool TryUser(HttpContext http, out Guid userId) =>
        Guid.TryParse(http.User.FindFirstValue("sub"), out userId);

    private static AccountDeletionStatus Status(AccountDeletionRequest request) =>
        new(request.Reference, request.CompletedAtUtc is not null ? "Account deletion complete." : request.ApplicationErasedAtUtc is not null ? "RepPath data removed. Processor and backup removal pending."
                : request.ConfirmedAtUtc is null ? "Awaiting confirmation" : "Pending data removal",
            request.RequestedAtUtc, request.ConfirmedAtUtc, request.ApplicationErasedAtUtc, request.CompletedAtUtc);
}
