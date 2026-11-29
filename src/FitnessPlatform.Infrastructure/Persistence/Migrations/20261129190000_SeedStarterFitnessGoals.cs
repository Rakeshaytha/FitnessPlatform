using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261129190000_SeedStarterFitnessGoals")]
public sealed class SeedStarterFitnessGoals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO [FitnessGoals] ([Code], [Name], [Description], [IsActive])
            SELECT goals.[Code], goals.[Name], goals.[Description], 1
            FROM (VALUES
                (N'WEIGHT_LOSS', N'Weight loss', N'Work toward a lower body weight.'),
                (N'MUSCLE_GAIN', N'Build muscle', N'Increase muscle mass through resistance training.'),
                (N'STRENGTH', N'Build strength', N'Improve strength through progressive training.'),
                (N'ENDURANCE', N'Improve endurance', N'Improve the ability to sustain physical activity.'),
                (N'GENERAL_FITNESS', N'General fitness', N'Build a consistent and balanced exercise routine.')
            ) goals ([Code], [Name], [Description])
            WHERE NOT EXISTS (SELECT 1 FROM [FitnessGoals] existing WHERE existing.[Code] = goals.[Code]);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve catalog records and member selections if the application is rolled back.
    }
}
