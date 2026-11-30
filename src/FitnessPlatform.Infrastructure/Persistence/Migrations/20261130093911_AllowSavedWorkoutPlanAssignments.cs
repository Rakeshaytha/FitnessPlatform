using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowSavedWorkoutPlanAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MemberWorkoutPlanAssignments_Status",
                table: "MemberWorkoutPlanAssignments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MemberWorkoutPlanAssignments_Status",
                table: "MemberWorkoutPlanAssignments",
                sql: "[Status] IN ('Active', 'Inactive', 'Completed', 'Cancelled', 'Saved')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MemberWorkoutPlanAssignments_Status",
                table: "MemberWorkoutPlanAssignments");

            migrationBuilder.Sql("UPDATE [MemberWorkoutPlanAssignments] SET [Status] = 'Inactive' WHERE [Status] = 'Saved'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MemberWorkoutPlanAssignments_Status",
                table: "MemberWorkoutPlanAssignments",
                sql: "[Status] IN ('Active', 'Inactive', 'Completed', 'Cancelled')");
        }
    }
}
