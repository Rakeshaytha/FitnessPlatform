namespace FitnessPlatform.Contracts.Profiles;

public sealed record GymSearchRequest(string? Address, double? Latitude, double? Longitude);
public sealed record NearbyGym(string Name, string? Address, string? MapUrl);
public sealed record SaveGymRequest(string? Name);

public sealed record GymEquipmentResponse(string? GymName, List<string> AvailableEquipment, IReadOnlyList<string> EquipmentOptions);
public sealed record SaveGymEquipmentRequest(string GymName, List<string> AvailableEquipment);
public sealed record GymExerciseAlternatives(string? GymName, string? Notice, List<GymExerciseOption> Exercises);
public sealed record GymExerciseOption(Guid Id, string Name, string Equipment, string? ExerciseType = null, string? TrackingMode = null);
