using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    CuisineCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DietCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Source = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ExternalId = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    SourceUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Published = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_CuisineCode_Published_DietCode",
                table: "Recipes",
                columns: new[] { "CuisineCode", "Published", "DietCode" });

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_Source_ExternalId",
                table: "Recipes",
                columns: new[] { "Source", "ExternalId" },
                unique: true);

            // Source links only. Admin review determines diet classification and publication.
            migrationBuilder.InsertData(
                table: "Recipes",
                columns: new[] { "Id", "Name", "CuisineCode", "Source", "ExternalId", "SourceUrl", "Published" },
                values: new object[,]
                {
                    { new Guid("32d89d35-8958-5f07-bfa4-3ee4172277fb"), "Pohe (Spiced Flattened Rice)", "indian", "wikibooks", "Cookbook:Pohe_(Spiced_Flattened_Rice)", "https://en.wikibooks.org/wiki/Cookbook%3APohe_%28Spiced_Flattened_Rice%29", false },
                    { new Guid("f60291f2-549d-51fb-a6c7-f64cefa981b7"), "Chapati", "indian", "wikibooks", "Cookbook:Chapati", "https://en.wikibooks.org/wiki/Cookbook%3AChapati", false },
                    { new Guid("f6c77a02-87d6-593c-b0ca-0f40c947589e"), "Ratatouille II", "french", "wikibooks", "Cookbook:Ratatouille_II", "https://en.wikibooks.org/wiki/Cookbook%3ARatatouille_II", false },
                    { new Guid("a04c71a0-3043-5d13-b198-deb6dd7ee4a1"), "Tabbouleh I", "middle-eastern", "wikibooks", "Cookbook:Tabbouleh_I", "https://en.wikibooks.org/wiki/Cookbook%3ATabbouleh_I", false },
                    { new Guid("99a20f16-f1b6-5027-a52e-fe948dd42e8d"), "Pad Thai", "thai", "wikibooks", "Cookbook:Pad_Thai", "https://en.wikibooks.org/wiki/Cookbook%3APad_Thai", false },
                    { new Guid("1e772a8c-4ab3-5f5a-9391-bca1157ee52c"), "Daigakuimo (Japanese Candied Sweet Potato)", "japanese", "wikibooks", "Cookbook:Daigakuimo_(Japanese_Candied_Sweet_Potato)", "https://en.wikibooks.org/wiki/Cookbook%3ADaigakuimo_%28Japanese_Candied_Sweet_Potato%29", false },
                    { new Guid("1f72a41c-5b8e-5938-a203-ddf8c90e07cd"), "Ayran (Turkish Yogurt Drink)", "turkish", "wikibooks", "Cookbook:Ayran_(Turkish_Yogurt_Drink)", "https://en.wikibooks.org/wiki/Cookbook%3AAyran_%28Turkish_Yogurt_Drink%29", false },
                    { new Guid("8916c80c-8042-5579-af45-b56914d1fc48"), "Arancini (Italian Fried Rice Balls)", "italian", "wikibooks", "Cookbook:Arancini_(Italian_Fried_Rice_Balls)", "https://en.wikibooks.org/wiki/Cookbook%3AArancini_%28Italian_Fried_Rice_Balls%29", false }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Recipes");
        }
    }
}
