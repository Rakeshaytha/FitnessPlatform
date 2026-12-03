namespace FitnessPlatform.Contracts.Authentication;

public sealed record GoogleStartRequest(string Client, string Challenge);
public sealed record GoogleStartResponse(string Url);
public sealed record GoogleExchangeRequest(string Code, string State, string Verifier);
