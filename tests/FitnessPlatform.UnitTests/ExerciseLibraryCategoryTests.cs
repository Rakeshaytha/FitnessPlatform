using FitnessPlatform.Contracts.Exercises;
using Xunit;

namespace FitnessPlatform.UnitTests;

public sealed class ExerciseLibraryCategoryTests
{
    [Theory]
    [InlineData("Upper Body - Arms & Shoulders", true)]
    [InlineData("Upper Body - Back", true)]
    [InlineData("Upper Body - Chest", true)]
    [InlineData("Upper Body - Shoulders", true)]
    [InlineData("upper-body: chest", true)]
    [InlineData("Biceps", true)]
    [InlineData("Calves", false)]
    [InlineData("Abdominals", false)]
    [InlineData("Cardiovascular & Full Body", false)]
    public void ClassifiesUpperBodyBrowseLabels(string label, bool isUpperBody) =>
        Assert.Equal(isUpperBody, ExerciseBodyRegion.IsUpperBodyCategory(label));
}
