using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNutritionMaster : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NutritionIngredients",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    EnergyKcal = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: true),
                    ProteinGrams = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    CarbohydrateGrams = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    FatGrams = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    AllergenInformation = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NutritionIngredients", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MealTemplateIngredients",
                columns: table => new
                {
                    MealTemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NutritionIngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Grams = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MealTemplateIngredients", x => new { x.MealTemplateId, x.NutritionIngredientId });
                    table.ForeignKey(
                        name: "FK_MealTemplateIngredients_MealTemplates_MealTemplateId",
                        column: x => x.MealTemplateId,
                        principalTable: "MealTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MealTemplateIngredients_NutritionIngredients_NutritionIngredientId",
                        column: x => x.NutritionIngredientId,
                        principalTable: "NutritionIngredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MealTemplateIngredients_NutritionIngredientId",
                table: "MealTemplateIngredients",
                column: "NutritionIngredientId");

            migrationBuilder.CreateIndex(
                name: "IX_NutritionIngredients_Code",
                table: "NutritionIngredients",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MealTemplateIngredients");

            migrationBuilder.DropTable(
                name: "NutritionIngredients");
        }
    }
}
