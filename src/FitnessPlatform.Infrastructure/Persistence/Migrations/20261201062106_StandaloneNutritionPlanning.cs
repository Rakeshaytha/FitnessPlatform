using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StandaloneNutritionPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DailyCalories",
                table: "MealTemplates",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "NutritionProfessionals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Specialty = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Language = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Location = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Credential = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Verified = table.Column<bool>(type: "bit", nullable: false),
                    Available = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NutritionProfessionals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NutritionDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SampleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Cuisine = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DietType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DailyCalories = table.Column<int>(type: "int", nullable: true),
                    Schedule = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ProfessionalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SharedHeightCm = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    SharedWeightKg = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    SharedAllergies = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ShareProfile = table.Column<bool>(type: "bit", nullable: false),
                    Feedback = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NutritionDrafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NutritionDrafts_NutritionProfessionals_ProfessionalId",
                        column: x => x.ProfessionalId,
                        principalTable: "NutritionProfessionals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NutritionDrafts_UserProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "UserProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NutritionDrafts_ProfessionalId",
                table: "NutritionDrafts",
                column: "ProfessionalId");

            migrationBuilder.CreateIndex(
                name: "IX_NutritionDrafts_ProfileId_CreatedAtUtc",
                table: "NutritionDrafts",
                columns: new[] { "ProfileId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NutritionDrafts_Status_CreatedAtUtc",
                table: "NutritionDrafts",
                columns: new[] { "Status", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NutritionDrafts");

            migrationBuilder.DropTable(
                name: "NutritionProfessionals");

            migrationBuilder.DropColumn(
                name: "DailyCalories",
                table: "MealTemplates");
        }
    }
}
