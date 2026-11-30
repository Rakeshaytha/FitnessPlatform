using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMemberWorkoutPlansAndNutrition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Cuisine",
                table: "WorkoutPlans",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DietType",
                table: "WorkoutPlans",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NutritionGoal",
                table: "WorkoutPlans",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerProfileId",
                table: "WorkoutPlans",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkoutPlans_OwnerProfileId",
                table: "WorkoutPlans",
                column: "OwnerProfileId");

            migrationBuilder.AddForeignKey(
                name: "FK_WorkoutPlans_UserProfiles_OwnerProfileId",
                table: "WorkoutPlans",
                column: "OwnerProfileId",
                principalTable: "UserProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkoutPlans_UserProfiles_OwnerProfileId",
                table: "WorkoutPlans");

            migrationBuilder.DropIndex(
                name: "IX_WorkoutPlans_OwnerProfileId",
                table: "WorkoutPlans");

            migrationBuilder.DropColumn(
                name: "Cuisine",
                table: "WorkoutPlans");

            migrationBuilder.DropColumn(
                name: "DietType",
                table: "WorkoutPlans");

            migrationBuilder.DropColumn(
                name: "NutritionGoal",
                table: "WorkoutPlans");

            migrationBuilder.DropColumn(
                name: "OwnerProfileId",
                table: "WorkoutPlans");
        }
    }
}
