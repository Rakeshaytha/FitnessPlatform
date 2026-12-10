using System.Security.Claims;
using System.Text.Json;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class MemberSupportEndpoints
{
    internal const string RateLimitPolicy = "member-support-create";
    private const string Prefix = "support-";
    private const string SafetyUrgentGuidance =
        "If you experienced pain, dizziness, or injury, stop exercising immediately and seek qualified medical care. Our safety team prioritizes content concern reports.";

    internal static void MapMemberSupport(this IEndpointRouteBuilder app)
    {
        var member = app.MapGroup("/api/member/support").RequireAuthorization(policy => policy.RequireRole("Member"));
        member.MapGet("", async (HttpContext http, FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!TryUser(http, out var id)) return Results.Unauthorized();
            return Results.Ok(await ReadMemberAsync(db, id, ct));
        });

        member.MapPost("", async (CreateSupportRequest input, HttpContext http, FitnessPlatformDbContext db,
            TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!TryUser(http, out var id)) return Results.Unauthorized();
            var message = input.Message?.Trim();
            if (!MemberSupportCategories.All.Contains(input.Category, StringComparer.Ordinal) || message is null || message.Length is < 1 or > 2000)
                return Results.BadRequest(new { Error = "Choose a category and enter a message of up to 2,000 characters." });
            var used = await db.Set<AppPreference>().CountAsync(row => row.OwnerId == id && row.Category.StartsWith(Prefix), ct);
            if (used >= 100) return Results.Conflict(new { Error = "Your support request limit has been reached." });
            var reference = Guid.NewGuid();
            var now = clock.GetUtcNow();
            var priority = input.Category switch
            {
                "Content concern" => "SafetyUrgent",
                "Accessibility" => "AccessibilityEscalation",
                _ => "Normal"
            };
            var urgentGuidance = input.Category == "Content concern" ? SafetyUrgentGuidance : null;
            var request = new MemberSupportRequest(reference, input.Category, message, "Open", null, now, now, priority, urgentGuidance);
            db.Add(new AppPreference { OwnerId = id, Category = Prefix + reference.ToString("N"), Value = JsonSerializer.Serialize(request) });
            await db.SaveChangesAsync(ct);
            return Results.Ok(request);
        }).RequireRateLimiting(RateLimitPolicy).AddEndpointFilter<SerializableTransactionFilter>();

        var admin = app.MapGroup("/api/admin/support").RequireAuthorization(policy => policy.RequireRole("Admin"));
        admin.MapGet("", async (int? page, string? category, string? priority, HttpContext http, FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (page is < 1 or > 100000) return Results.BadRequest();
            var items = await ReadAsync(db.Set<AppPreference>(), ct, ((page ?? 1) - 1) * 50, 50);
            if (!string.IsNullOrWhiteSpace(category))
                items = items.Where(r => string.Equals(r.Category, category.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            if (!string.IsNullOrWhiteSpace(priority))
                items = items.Where(r => string.Equals(r.Priority, priority.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            return Results.Ok(items);
        });
        admin.MapPut("/{reference:guid}", async (Guid reference, UpdateSupportRequest input, HttpContext http,
            FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var reply = input.Reply?.Trim();
            if (input.Status is not ("Open" or "In review" or "Resolved") || reply?.Length > 2000)
                return Results.BadRequest();
            var key = Prefix + reference.ToString("N");
            var row = await db.Set<AppPreference>().SingleOrDefaultAsync(item => item.Category == key, ct);
            if (row is null) return Results.NotFound();
            var request = JsonSerializer.Deserialize<MemberSupportRequest>(row.Value)!;
            request = request with { Status = input.Status, Reply = reply, UpdatedAtUtc = clock.GetUtcNow() };
            row.Value = JsonSerializer.Serialize(request);
            await db.SaveChangesAsync(ct);
            return Results.Ok(request);
        }).AddEndpointFilter<SerializableTransactionFilter>();
    }

    internal static Task<MemberSupportRequest[]> ReadMemberAsync(FitnessPlatformDbContext db, Guid id, CancellationToken ct) =>
        ReadAsync(db.Set<AppPreference>().Where(row => row.OwnerId == id), ct);

    private static async Task<MemberSupportRequest[]> ReadAsync(IQueryable<AppPreference> rows, CancellationToken ct,
        int skip = 0, int take = 100)
    {
        var values = await rows.AsNoTracking().Where(row => row.Category.StartsWith(Prefix))
            .OrderBy(row => row.Category).ThenBy(row => row.OwnerId).Skip(skip).Take(take)
            .Select(row => row.Value).ToListAsync(ct);
        return values.Select(value => JsonSerializer.Deserialize<MemberSupportRequest>(value)!)
            .OrderByDescending(request => request.CreatedAtUtc).ToArray();
    }

    private static bool TryUser(HttpContext http, out Guid id) => Guid.TryParse(http.User.FindFirstValue("sub"), out id);
}
