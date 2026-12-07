using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261207103000_TrackAccountDeletionCompletion")]
public sealed class TrackAccountDeletionCompletion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>("CompletedAtUtc", "AccountDeletionRequests", nullable: true);
        migrationBuilder.AddColumn<Guid>("CompletedBy", "AccountDeletionRequests", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("CompletedBy", "AccountDeletionRequests");
        migrationBuilder.DropColumn("CompletedAtUtc", "AccountDeletionRequests");
    }
}
