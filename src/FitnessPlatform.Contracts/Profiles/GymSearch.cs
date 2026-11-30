namespace FitnessPlatform.Contracts.Profiles;

public sealed record GymSearchRequest(string? Address, double? Latitude, double? Longitude);
public sealed record NearbyGym(string Name, string? Address, string? MapUrl);
public sealed record SaveGymRequest(string? Name);
