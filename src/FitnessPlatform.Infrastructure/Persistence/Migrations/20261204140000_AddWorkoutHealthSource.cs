using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261204140000_AddWorkoutHealthSource")]
public sealed class AddWorkoutHealthSource : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "HealthSource", table: "WorkoutSessions", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "HealthSource", table: "WorkoutSessions");
}
