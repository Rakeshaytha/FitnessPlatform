using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMasterSamples : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "NutritionIngredients",
                columns: new[] { "Id", "Code", "Name", "EnergyKcal", "ProteinGrams", "CarbohydrateGrams", "FatGrams", "IsActive" },
                values: new object[,]
                {
                    { new Guid("6194de35-0b05-59ec-86d4-e6f2163b9db7"), "EXT-FCE2958BD951CC3C6C897CB4EC4EBCDC", "Sample rolled oats", 379m, 13.15m, 67.7m, 6.52m, false },
                    { new Guid("67375080-a5a8-54df-a9a0-cc11352521b4"), "EXT-270F5A3B3682C484185AECDE63EEEC4B", "Sample cooked chickpeas", 164m, 8.86m, 27.42m, 2.59m, false },
                    { new Guid("f13e27de-9bcb-551d-a49e-5052822726b2"), "EXT-13FDD510BEF9B51A84F94FE0BA44F349", "Sample cooked brown rice", 123m, 2.74m, 25.58m, 0.97m, false },
                    { new Guid("a9a33d99-63a9-5294-b6ad-84ec85a6d4bd"), "EXT-F7E9C72A225C1D758BBA6093C7CFF762", "Sample plain yogurt", 61m, 3.47m, 4.66m, 3.25m, false },
                    { new Guid("e6d97ac2-1652-5cf7-8096-3b9ddfaf316f"), "EXT-D5A2197DDC590C4F4FB853611D5EE748", "Sample cooked lentils", 116m, 9.02m, 20.13m, 0.38m, false }
                });
            migrationBuilder.InsertData(
                table: "TrainerListings",
                columns: new[] { "Id", "Name", "Specialties", "ProfileUrl", "Available" },
                values: new object[,]
                {
                    { new Guid("cee6bc0e-e836-c02a-13bc-80508b855adf"), "Demo Trainer - Strength", "Strength training and beginner workout planning", "https://example.com/", false },
                    { new Guid("89ccaeb6-a361-cc37-ba97-cfe588f70279"), "Demo Trainer - Mobility", "Mobility and low-impact training", "https://example.com/", false },
                    { new Guid("00eb2d61-68f5-b961-f5d7-0e61b39ac2bd"), "Demo Trainer - Endurance", "Endurance and aerobic training", "https://example.com/", false }
                });

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData("NutritionIngredients", "Id", new Guid("6194de35-0b05-59ec-86d4-e6f2163b9db7"));
            migrationBuilder.DeleteData("NutritionIngredients", "Id", new Guid("67375080-a5a8-54df-a9a0-cc11352521b4"));
            migrationBuilder.DeleteData("NutritionIngredients", "Id", new Guid("f13e27de-9bcb-551d-a49e-5052822726b2"));
            migrationBuilder.DeleteData("NutritionIngredients", "Id", new Guid("a9a33d99-63a9-5294-b6ad-84ec85a6d4bd"));
            migrationBuilder.DeleteData("NutritionIngredients", "Id", new Guid("e6d97ac2-1652-5cf7-8096-3b9ddfaf316f"));
            migrationBuilder.DeleteData("TrainerListings", "Id", new Guid("cee6bc0e-e836-c02a-13bc-80508b855adf"));
            migrationBuilder.DeleteData("TrainerListings", "Id", new Guid("89ccaeb6-a361-cc37-ba97-cfe588f70279"));
            migrationBuilder.DeleteData("TrainerListings", "Id", new Guid("00eb2d61-68f5-b961-f5d7-0e61b39ac2bd"));

        }
    }
}
