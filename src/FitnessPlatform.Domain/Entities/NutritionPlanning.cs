namespace FitnessPlatform.Domain.Entities;

public sealed class NutritionProfessional
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Specialty { get; set; } = "";
    public string Language { get; set; } = "";
    public string Location { get; set; } = "";
    public string Credential { get; set; } = "";
    public bool Verified { get; set; }
    public bool Available { get; set; }
}

public sealed class NutritionDraft
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProfileId { get; set; }
    public Guid SampleId { get; set; }
    public string Name { get; set; } = "";
    public string Cuisine { get; set; } = "";
    public string DietType { get; set; } = "";
    public int? DailyCalories { get; set; }
    public string Schedule { get; set; } = "";
    public Guid? ProfessionalId { get; set; }
    public NutritionProfessional? Professional { get; set; }
    public string Status { get; set; } = "Draft";
    public decimal? SharedHeightCm { get; set; }
    public decimal? SharedWeightKg { get; set; }
    public string? SharedAllergies { get; set; }
    public bool ShareProfile { get; set; }
    public string? Feedback { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
