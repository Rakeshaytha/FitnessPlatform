using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitnessPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DirectExerciseLogging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkoutSessions_DayNumber",
                table: "WorkoutSessions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkoutSessions_PlanVersion",
                table: "WorkoutSessions");

            migrationBuilder.DropIndex(
                name: "IX_WorkoutSessionExercises_WorkoutSessionId_WorkoutPlanExerciseId",
                table: "WorkoutSessionExercises");

            migrationBuilder.AlterColumn<Guid>(
                name: "WorkoutPlanId",
                table: "WorkoutSessions",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AlterColumn<Guid>(
                name: "WorkoutPlanDayId",
                table: "WorkoutSessions",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AlterColumn<Guid>(
                name: "MemberWorkoutPlanAssignmentId",
                table: "WorkoutSessions",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AlterColumn<Guid>(
                name: "WorkoutPlanExerciseId",
                table: "WorkoutSessionExercises",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkoutSessions_DayNumber",
                table: "WorkoutSessions",
                sql: "([WorkoutPlanDayId] IS NULL AND [WorkoutDayNumber] = 0) OR ([WorkoutPlanDayId] IS NOT NULL AND [WorkoutDayNumber] > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkoutSessions_PlanSource",
                table: "WorkoutSessions",
                sql: "([WorkoutPlanId] IS NULL AND [WorkoutPlanDayId] IS NULL AND [MemberWorkoutPlanAssignmentId] IS NULL AND [Status] = 'Completed') OR ([WorkoutPlanId] IS NOT NULL AND [WorkoutPlanDayId] IS NOT NULL AND [MemberWorkoutPlanAssignmentId] IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkoutSessions_PlanVersion",
                table: "WorkoutSessions",
                sql: "([WorkoutPlanId] IS NULL AND [WorkoutPlanVersionNumber] = 0) OR ([WorkoutPlanId] IS NOT NULL AND [WorkoutPlanVersionNumber] > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_WorkoutSessionExercises_WorkoutSessionId_WorkoutPlanExerciseId",
                table: "WorkoutSessionExercises",
                columns: new[] { "WorkoutSessionId", "WorkoutPlanExerciseId" },
                unique: true,
                filter: "[WorkoutPlanExerciseId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkoutSessions_DayNumber",
                table: "WorkoutSessions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkoutSessions_PlanSource",
                table: "WorkoutSessions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkoutSessions_PlanVersion",
                table: "WorkoutSessions");

            migrationBuilder.DropIndex(
                name: "IX_WorkoutSessionExercises_WorkoutSessionId_WorkoutPlanExerciseId",
                table: "WorkoutSessionExercises");

            migrationBuilder.AlterColumn<Guid>(
                name: "WorkoutPlanId",
                table: "WorkoutSessions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "WorkoutPlanDayId",
                table: "WorkoutSessions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "MemberWorkoutPlanAssignmentId",
                table: "WorkoutSessions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "WorkoutPlanExerciseId",
                table: "WorkoutSessionExercises",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkoutSessions_DayNumber",
                table: "WorkoutSessions",
                sql: "[WorkoutDayNumber] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkoutSessions_PlanVersion",
                table: "WorkoutSessions",
                sql: "[WorkoutPlanVersionNumber] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_WorkoutSessionExercises_WorkoutSessionId_WorkoutPlanExerciseId",
                table: "WorkoutSessionExercises",
                columns: new[] { "WorkoutSessionId", "WorkoutPlanExerciseId" },
                unique: true);
        }
    }
}
