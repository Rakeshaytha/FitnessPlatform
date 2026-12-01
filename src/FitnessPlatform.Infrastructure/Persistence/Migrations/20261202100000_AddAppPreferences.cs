using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261202100000_AddAppPreferences")]
public sealed class AddAppPreferences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AppPreferences",
            columns: table => new
            {
                Category = table.Column<string>(maxLength: 48, nullable: false),
                OwnerId = table.Column<Guid>(nullable: false),
                Value = table.Column<string>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_AppPreferences", row => new { row.Category, row.OwnerId }));
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("AppPreferences");
}
