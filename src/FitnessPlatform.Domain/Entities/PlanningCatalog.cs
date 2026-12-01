namespace FitnessPlatform.Domain.Entities;

public sealed class MealTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string DietType { get; set; } = "";
    public string Cuisine { get; set; } = "";
    public string Schedule { get; set; } = "";
    public bool Published { get; set; }
    public int? DailyCalories { get; set; }
}

public sealed class TrainerListing
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Specialties { get; set; } = "";
    public string ProfileUrl { get; set; } = "";
    public bool Available { get; set; }
}
