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
    private const string Prefix = "support-";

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
            var request = new MemberSupportRequest(reference, input.Category, message, "Open", null, now, now);
            db.Add(new AppPreference { OwnerId = id, Category = Prefix + reference.ToString("N"), Value = JsonSerializer.Serialize(request) });
            await db.SaveChangesAsync(ct);
            return Results.Ok(request);
        }).AddEndpointFilter<SerializableTransactionFilter>();

        var admin = app.MapGroup("/api/admin/support").RequireAuthorization(policy => policy.RequireRole("Admin"));
        admin.MapGet("", async (int? page, HttpContext http, FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (page is < 1 or > 100000) return Results.BadRequest();
            return Results.Ok(await ReadAsync(db.Set<AppPreference>(), ct, ((page ?? 1) - 1) * 50, 50));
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
