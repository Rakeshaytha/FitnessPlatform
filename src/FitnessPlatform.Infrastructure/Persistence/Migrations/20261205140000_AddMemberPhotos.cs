using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261205140000_AddMemberPhotos")]
public sealed class AddMemberPhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var table in new[] { "Exercises", "UserProfiles" })
            migrationBuilder.AlterColumn<string>("ImageUrl", table, type: "nvarchar(max)", nullable: true,
                oldClrType: typeof(string), oldType: "nvarchar(1000)", oldMaxLength: 1000, oldNullable: true);
        migrationBuilder.AddColumn<string>("CoverPhoto", "WorkoutPlans", type: "nvarchar(max)", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("CoverPhoto", "WorkoutPlans");
        migrationBuilder.Sql("UPDATE Exercises SET ImageUrl = NULL WHERE LEN(ImageUrl) > 1000; UPDATE UserProfiles SET ImageUrl = NULL WHERE LEN(ImageUrl) > 1000;");
        foreach (var table in new[] { "Exercises", "UserProfiles" })
            migrationBuilder.AlterColumn<string>("ImageUrl", table, type: "nvarchar(1000)", maxLength: 1000, nullable: true,
                oldClrType: typeof(string), oldType: "nvarchar(max)", oldNullable: true);
    }
}
