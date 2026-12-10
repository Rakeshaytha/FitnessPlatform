using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261207100000_AddAccountDeletionRequests")]
public sealed class AddAccountDeletionRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AccountDeletionRequests",
            columns: table => new
            {
                Reference = table.Column<Guid>(nullable: false),
                UserId = table.Column<Guid>(nullable: false),
                RequestedAtUtc = table.Column<DateTimeOffset>(nullable: false),
                ConfirmedAtUtc = table.Column<DateTimeOffset>(nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_AccountDeletionRequests", row => row.Reference));
        migrationBuilder.CreateIndex("IX_AccountDeletionRequests_UserId", "AccountDeletionRequests", "UserId", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("AccountDeletionRequests");
}
