using System.Text.RegularExpressions;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.IntegrationTests;

public sealed class MigrationDeploymentVerificationTests
{
    private const string PreDec10Migration = "20261208082116_AddWorkoutFreestyleLogging";

    private static FitnessPlatformDbContext CreateContext(string databaseName)
    {
        var options = new DbContextOptionsBuilder<FitnessPlatformDbContext>()
            .UseSqlServer(FitnessPlatformWebApplicationFactory.BuildTestConnectionString(databaseName))
            .Options;
        return new FitnessPlatformDbContext(options);
    }

    [Fact]
    public async Task CleanInstallAppliesAllMigrationsAndHasNoPendingModelChanges()
    {
        var dbName = $"FitnessPlatformMigClean_{Guid.NewGuid():N}";
        await using var db = CreateContext(dbName);
        try
        {
            Assert.False(db.Database.HasPendingModelChanges(), "EF Core model has pending changes not captured in a migration.");

            await db.Database.MigrateAsync();

            var all = db.Database.GetMigrations().ToArray();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();

            Assert.NotEmpty(all);
            Assert.Equal(all.Length, applied.Length);
            Assert.Empty(pending);

            var deletedCount = await db.Set<FitnessPlatform.Domain.Entities.DeletedManualWorkout>().CountAsync();
            Assert.Equal(0, deletedCount);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task IncrementalUpgradeFromPreDec10PreservesExistingProfilesAndAppliesLatestMigrations()
    {
        var dbName = $"FitnessPlatformMigUpgrade_{Guid.NewGuid():N}";
        await using var db = CreateContext(dbName);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(PreDec10Migration);

            var appliedBefore = (await db.Database.GetAppliedMigrationsAsync()).ToHashSet(StringComparer.Ordinal);
            Assert.Contains(PreDec10Migration, appliedBefore);
            Assert.DoesNotContain("20261210035557_AddManualPlusMembership", appliedBefore);
            Assert.DoesNotContain("20261210091425_AddManualWorkoutDeletionTombstones", appliedBefore);
            Assert.DoesNotContain("20261210105507_AddOfflinePlanWorkoutSubmission", appliedBefore);

            var userId = Guid.NewGuid();
            var profileId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO AspNetUsers (
                    Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
                    SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled,
                    LockoutEnabled, AccessFailedCount, IsActive, CreatedAtUtc
                )
                VALUES (
                    {userId}, {"upgrade@example.test"}, {"UPGRADE@EXAMPLE.TEST"}, {"upgrade@example.test"}, {"UPGRADE@EXAMPLE.TEST"}, 1,
                    {Guid.NewGuid().ToString("N")}, {Guid.NewGuid().ToString("N")}, 0, 0,
                    0, 0, 1, {DateTime.UtcNow}
                );
                INSERT INTO UserProfiles (
                    Id, UserId, FirstName, LastName, DateOfBirth,
                    CountryCode, CreatedAtUtc, UpdatedAtUtc
                )
                VALUES (
                    {profileId}, {userId}, {"Upgrade"}, {"Member"}, {new DateOnly(1992, 5, 10)},
                    {"AE"}, {DateTime.UtcNow}, {DateTime.UtcNow}
                );
                """);

            await migrator.MigrateAsync();

            var pendingAfter = (await db.Database.GetPendingMigrationsAsync()).ToArray();
            Assert.Empty(pendingAfter);

            var profile = await db.UserProfiles.AsNoTracking().SingleAsync(p => p.Id == profileId);
            Assert.False(profile.HasActivePlusMembership);

            var hasSubmissionHashColumn = await db.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.columns WHERE object_id = OBJECT_ID(N'WorkoutSessions') AND name = N'OfflineSubmissionHash' AND is_nullable = 1")
                .SingleAsync();
            Assert.Equal(1, hasSubmissionHashColumn);

            var hasTombstonesTable = await db.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = N'DeletedManualWorkouts'")
                .SingleAsync();
            Assert.Equal(1, hasTombstonesTable);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task IdempotentDeploymentScriptExecutesCleanlyTwice()
    {
        var dbName = $"FitnessPlatformMigScript_{Guid.NewGuid():N}";
        await using var db = CreateContext(dbName);
        var connectionString = FitnessPlatformWebApplicationFactory.BuildTestConnectionString(dbName);
        var masterConnectionString = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;

        try
        {
            var migrator = db.GetService<IMigrator>();
            var script = migrator.GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
            Assert.False(string.IsNullOrWhiteSpace(script));

            await using (var master = new SqlConnection(masterConnectionString))
            {
                await master.OpenAsync();
                await using var create = master.CreateCommand();
                create.CommandText = $"CREATE DATABASE [{dbName}];";
                await create.ExecuteNonQueryAsync();
            }

            var batches = Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                .Select(batch => batch.Trim())
                .Where(batch => batch.Length > 0)
                .ToArray();

            await ExecuteBatchesAsync(connectionString, batches);
            // Execute a second time to verify idempotency for production re-runs.
            await ExecuteBatchesAsync(connectionString, batches);

            var all = db.Database.GetMigrations().ToArray();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Equal(all.Length, applied.Length);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task ExecuteBatchesAsync(string connectionString, IReadOnlyList<string> batches)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var batch in batches)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            command.CommandTimeout = 120;
            await command.ExecuteNonQueryAsync();
        }
    }
}
