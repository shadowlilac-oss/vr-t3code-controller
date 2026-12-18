namespace VrT3Code.Protocol.Auth;

public sealed record T3EnvironmentInfo(
    string EnvironmentId,
    string Label,
    string? Version);

public sealed record T3AuthSession(
    string? AccessToken,
    bool IsAuthenticated,
    T3EnvironmentInfo Environment,
    DateTimeOffset AuthenticatedAt);
