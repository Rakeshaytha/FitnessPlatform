using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMasterOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MasterOptions",
                columns: table => new
                {
                    Category = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MasterOptions", x => new { x.Category, x.Code });
                });

            migrationBuilder.InsertData(
                table: "MasterOptions",
                columns: new[] { "Category", "Code", "IsActive", "SortOrder", "Value" },
                values: new object[,]
                {
                    { "cuisine", "african", true, 2, "African" },
                    { "cuisine", "american", true, 3, "American" },
                    { "cuisine", "caribbean", true, 4, "Caribbean" },
                    { "cuisine", "chinese", true, 5, "Chinese" },
                    { "cuisine", "emirati", true, 6, "Emirati" },
                    { "cuisine", "french", true, 7, "French" },
                    { "cuisine", "indian", true, 8, "Indian" },
                    { "cuisine", "italian", true, 9, "Italian" },
                    { "cuisine", "japanese", true, 10, "Japanese" },
                    { "cuisine", "korean", true, 11, "Korean" },
                    { "cuisine", "latin-american", true, 12, "Latin American" },
                    { "cuisine", "mediterranean", true, 13, "Mediterranean" },
                    { "cuisine", "mexican", true, 14, "Mexican" },
                    { "cuisine", "middle-eastern", true, 15, "Middle Eastern" },
                    { "cuisine", "no-preference", true, 1, "No preference" },
                    { "cuisine", "other", true, 21, "Other" },
                    { "cuisine", "pakistani", true, 16, "Pakistani" },
                    { "cuisine", "southeast-asian", true, 17, "Southeast Asian" },
                    { "cuisine", "thai", true, 18, "Thai" },
                    { "cuisine", "turkish", true, 19, "Turkish" },
                    { "cuisine", "vietnamese", true, 20, "Vietnamese" },
                    { "diet-type", "flexitarian", true, 6, "Flexitarian" },
                    { "diet-type", "no-preference", true, 1, "No preference" },
                    { "diet-type", "omnivore", true, 2, "Omnivore" },
                    { "diet-type", "other", true, 7, "Other" },
                    { "diet-type", "pescatarian", true, 5, "Pescatarian" },
                    { "diet-type", "vegan", true, 4, "Vegan" },
                    { "diet-type", "vegetarian", true, 3, "Vegetarian" },
                    { "experience-level", "advanced", true, 3, "Advanced" },
                    { "experience-level", "beginner", true, 1, "Beginner" },
                    { "experience-level", "intermediate", true, 2, "Intermediate" },
                    { "training-location", "gym", true, 1, "Gym" },
                    { "training-location", "home", true, 2, "Home" },
                    { "training-location", "mixed", true, 4, "Mixed" },
                    { "training-location", "outdoor", true, 3, "Outdoor" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_MasterOptions_Category_Value",
                table: "MasterOptions",
                columns: new[] { "Category", "Value" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MasterOptions");
        }
    }
}
