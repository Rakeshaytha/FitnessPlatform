using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261204170000_AddSyncedWorkoutLinks")]
public sealed class AddSyncedWorkoutLinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>("HealthDistanceMeters", "WorkoutSessions", type: "decimal(12,2)", nullable: true);
        migrationBuilder.AddColumn<Guid>("ImportedWorkoutId", "WorkoutSessionExercises", nullable: true);
        migrationBuilder.AddColumn<string>("ImportedHealthSource", "WorkoutSessionExercises", maxLength: 32, nullable: true);
        migrationBuilder.CreateIndex("IX_WorkoutSessionExercises_ImportedWorkoutId", "WorkoutSessionExercises",
            "ImportedWorkoutId", unique: true, filter: "[ImportedWorkoutId] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_WorkoutSessionExercises_ImportedWorkoutId", "WorkoutSessionExercises");
        migrationBuilder.DropColumn("ImportedWorkoutId", "WorkoutSessionExercises");
        migrationBuilder.DropColumn("ImportedHealthSource", "WorkoutSessionExercises");
        migrationBuilder.DropColumn("HealthDistanceMeters", "WorkoutSessions");
    }
}
