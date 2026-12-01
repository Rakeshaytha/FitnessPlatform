using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class MasterOptionEndpoints
{
    private static readonly string[] Categories = ["diet-type", "cuisine", "training-location", "experience-level"];

    internal static void MapMasterOptions(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/master-options").WithTags("Master Data").RequireAuthorization();
        group.MapGet("/", async (FitnessPlatformDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await ReadAsync(db, activeOnly: true, ct)));
        group.MapGet("/all", async (FitnessPlatformDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await ReadAsync(db, activeOnly: false, ct))).RequireAuthorization(policy => policy.RequireRole("Admin"));
        group.MapPut("/{category}/{code}", SaveAsync).RequireAuthorization(policy => policy.RequireRole("Admin"))
            .AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static Task<List<MasterOptionResponse>> ReadAsync(FitnessPlatformDbContext db, bool activeOnly, CancellationToken ct) =>
        db.Set<MasterOption>().AsNoTracking().Where(item => !activeOnly || item.IsActive)
            .OrderBy(item => item.Category).ThenBy(item => item.SortOrder).ThenBy(item => item.Code)
            .Select(item => new MasterOptionResponse(item.Category, item.Code, item.Value, item.SortOrder, item.IsActive)).ToListAsync(ct);

    private static async Task<IResult> SaveAsync(string category, string code, SaveMasterOptionRequest input,
        FitnessPlatformDbContext db, CancellationToken ct)
    {
        var value = input.Value?.Trim();
        if (!Categories.Contains(category, StringComparer.Ordinal) || code.Length is < 1 or > 80 ||
            code.Any(character => !char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character != '-') ||
            value is not { Length: > 0 and <= 50 } || input.SortOrder < 0)
        {
            return Results.BadRequest(new { Error = "Provide a supported category, a lowercase code, a value, and a non-negative sort order." });
        }

        var options = db.Set<MasterOption>();
        var option = await options.FindAsync([category, code], ct);
        if (option is not null && !string.Equals(value, option.Value, StringComparison.Ordinal))
        {
            return Results.Conflict(new { Error = "Create a new code to change a value used by existing records." });
        }

        if (option is null)
        {
            if (await options.AnyAsync(item => item.Category == category && item.Value == value, ct))
                return Results.Conflict(new { Error = "This value already exists in this category." });

            option = new MasterOption { Category = category, Code = code, Value = value };
            options.Add(option);
        }

        option.IsActive = input.IsActive;
        option.SortOrder = input.SortOrder;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
