namespace VrT3Code.Domain.Models;

public enum ProviderKind
{
    Unknown = 0,
    Antigravity = 1,
    ClaudeAgent = 2,
    Codex = 3,
}

public sealed record EnvironmentSummary(
    string EnvironmentId,
    string Name,
    bool IsLocal,
    bool IsConnected);

public sealed record ProjectSummary(
    string ProjectId,
    string EnvironmentId,
    string Name,
    string Monogram,
    string WorkspacePath,
    string AccentHex);

public sealed record ProviderSummary(
    ProviderKind Kind,
    string ProviderId,
    string DisplayName,
    string DefaultModel,
    bool IsAvailable);

public static class ProviderKindParser
{
    public static ProviderKind Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ProviderKind.Unknown;
        }

        string normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Contains("antigravity", StringComparison.Ordinal) ||
            normalized.Contains("gemini", StringComparison.Ordinal))
        {
            return ProviderKind.Antigravity;
        }

        if (normalized.Contains("claude", StringComparison.Ordinal) ||
            normalized.Contains("anthropic", StringComparison.Ordinal))
        {
            return ProviderKind.ClaudeAgent;
        }

        if (normalized.Contains("codex", StringComparison.Ordinal) ||
            normalized.Contains("openai", StringComparison.Ordinal) ||
            normalized.Contains("gpt", StringComparison.Ordinal))
        {
            return ProviderKind.Codex;
        }

        return ProviderKind.Unknown;
    }

    public static string ToProtocolId(ProviderKind kind) => kind switch
    {
        ProviderKind.Antigravity => "antigravity",
        ProviderKind.ClaudeAgent => "claudeAgent",
        ProviderKind.Codex => "codex",
        _ => "unknown",
    };

    public static string ToDisplayName(ProviderKind kind) => kind switch
    {
        ProviderKind.Antigravity => "Antigravity",
        ProviderKind.ClaudeAgent => "Claude",
        ProviderKind.Codex => "Codex",
        _ => "Provider",
    };
}
