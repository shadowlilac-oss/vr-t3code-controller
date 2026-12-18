namespace VrT3Code.Domain.Models;

/// <summary>
/// Covers all built-in provider drivers and text-generator brands supported by T3 Code.
/// </summary>
public enum ProviderKind
{
    Unknown = 0,
    Antigravity = 1,
    ClaudeAgent = 2,
    Codex = 3,
    Cursor = 4,
    Grok = 5,
    Fx = 6,
    Kiro = 7,
    Muse = 8,
    OpenCode = 9,
    Pi = 10,
    AcpRegistry = 11,
    Anthropic = 12,
    OpenRouter = 13,
    Ollama = 14,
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

        if (normalized.Contains("claude", StringComparison.Ordinal))
        {
            return ProviderKind.ClaudeAgent;
        }

        if (normalized.Contains("anthropic", StringComparison.Ordinal))
        {
            return ProviderKind.Anthropic;
        }

        if (normalized.Contains("codex", StringComparison.Ordinal) ||
            normalized.Contains("openai", StringComparison.Ordinal) ||
            normalized.Contains("gpt", StringComparison.Ordinal))
        {
            return ProviderKind.Codex;
        }

        if (normalized.Contains("cursor", StringComparison.Ordinal))
        {
            return ProviderKind.Cursor;
        }

        if (normalized.Contains("grok", StringComparison.Ordinal))
        {
            return ProviderKind.Grok;
        }

        if (normalized == "fx" || normalized.StartsWith("fx-", StringComparison.Ordinal) || normalized.StartsWith("fx_", StringComparison.Ordinal))
        {
            return ProviderKind.Fx;
        }

        if (normalized.Contains("kiro", StringComparison.Ordinal))
        {
            return ProviderKind.Kiro;
        }

        if (normalized.Contains("muse", StringComparison.Ordinal))
        {
            return ProviderKind.Muse;
        }

        if (normalized.Contains("opencode", StringComparison.Ordinal))
        {
            return ProviderKind.OpenCode;
        }

        if (normalized == "pi" || normalized.StartsWith("pi-", StringComparison.Ordinal) || normalized.StartsWith("pi_", StringComparison.Ordinal))
        {
            return ProviderKind.Pi;
        }

        if (normalized.Contains("acpregistry", StringComparison.Ordinal) || normalized.Contains("acp-registry", StringComparison.Ordinal))
        {
            return ProviderKind.AcpRegistry;
        }

        if (normalized.Contains("openrouter", StringComparison.Ordinal))
        {
            return ProviderKind.OpenRouter;
        }

        if (normalized.Contains("ollama", StringComparison.Ordinal))
        {
            return ProviderKind.Ollama;
        }

        return ProviderKind.Unknown;
    }

    public static string ToProtocolId(ProviderKind kind) => kind switch
    {
        ProviderKind.Antigravity => "antigravity",
        ProviderKind.ClaudeAgent => "claudeAgent",
        ProviderKind.Codex => "codex",
        ProviderKind.Cursor => "cursor",
        ProviderKind.Grok => "grok",
        ProviderKind.Fx => "fx",
        ProviderKind.Kiro => "kiro",
        ProviderKind.Muse => "muse",
        ProviderKind.OpenCode => "opencode",
        ProviderKind.Pi => "pi",
        ProviderKind.AcpRegistry => "acpRegistry",
        ProviderKind.Anthropic => "anthropic",
        ProviderKind.OpenRouter => "openrouter",
        ProviderKind.Ollama => "ollama",
        _ => "unknown",
    };

    public static string ToDisplayName(ProviderKind kind) => kind switch
    {
        ProviderKind.Antigravity => "Antigravity",
        ProviderKind.ClaudeAgent => "Claude",
        ProviderKind.Codex => "Codex",
        ProviderKind.Cursor => "Grok Build",
        ProviderKind.Grok => "Grok Build",
        ProviderKind.Fx => "fx",
        ProviderKind.Kiro => "Kiro",
        ProviderKind.Muse => "Muse Code",
        ProviderKind.OpenCode => "OpenCode",
        ProviderKind.Pi => "Pi",
        ProviderKind.AcpRegistry => "ACP Registry",
        ProviderKind.Anthropic => "Anthropic",
        ProviderKind.OpenRouter => "OpenRouter",
        ProviderKind.Ollama => "Ollama",
        _ => "Provider",
    };
}
