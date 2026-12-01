namespace FitnessPlatform.Domain.Entities;

public sealed class Recipe
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string CuisineCode { get; set; } = "";
    public string? DietCode { get; set; }
    public string Source { get; set; } = "";
    public string ExternalId { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public bool Published { get; set; }
}
