using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261207101500_TrackAccountApplicationErasure")]
public sealed class TrackAccountApplicationErasure : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>("ApplicationErasedAtUtc", "AccountDeletionRequests", nullable: true);
        migrationBuilder.AddColumn<Guid>("ApplicationErasedBy", "AccountDeletionRequests", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("ApplicationErasedBy", "AccountDeletionRequests");
        migrationBuilder.DropColumn("ApplicationErasedAtUtc", "AccountDeletionRequests");
    }
}
