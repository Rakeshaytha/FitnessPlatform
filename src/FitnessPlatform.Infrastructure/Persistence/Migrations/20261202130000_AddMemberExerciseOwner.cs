using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261202130000_AddMemberExerciseOwner")]
public sealed class AddMemberExerciseOwner : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<Guid>(name: "OwnerUserId", table: "Exercises", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "OwnerUserId", table: "Exercises");
}
