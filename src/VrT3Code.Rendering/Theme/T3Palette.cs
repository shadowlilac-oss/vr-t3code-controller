using SkiaSharp;

namespace VrT3Code.Rendering.Theme;

/// <summary>
/// Authentic T3 Code dark UI palette. Clean dark neutrals with restrained semantic status colors.
/// </summary>
public static class T3Palette
{
    public static readonly SKColor PanelBackground = SKColor.Parse("#0d0d12");
    public static readonly SKColor CardBackground = SKColor.Parse("#14141b");
    public static readonly SKColor CardSelectedBackground = SKColor.Parse("#1a1a24");
    public static readonly SKColor CardHoverBackground = SKColor.Parse("#1d1d29");
    public static readonly SKColor ElevatedSurface = SKColor.Parse("#1e1e29");
    public static readonly SKColor UserBubbleBackground = SKColor.Parse("#1d1e2b");
    public static readonly SKColor CodeBlockBackground = SKColor.Parse("#12121a");
    public static readonly SKColor InlineCodeBackground = SKColor.Parse("#222230");

    public static readonly SKColor BorderSubtle = SKColor.Parse("#272736");
    public static readonly SKColor BorderStrong = SKColor.Parse("#3b3b50");
    public static readonly SKColor BorderSelected = SKColor.Parse("#5c5f7c");

    public static readonly SKColor TextPrimary = SKColor.Parse("#ececf1");
    public static readonly SKColor TextSecondary = SKColor.Parse("#a2a4b5");
    public static readonly SKColor TextMuted = SKColor.Parse("#72758a");
    public static readonly SKColor TextCode = SKColor.Parse("#d7d9ec");

    public static readonly SKColor StatusWorking = SKColor.Parse("#3b82f6");
    public static readonly SKColor StatusApproval = SKColor.Parse("#f59e0b");
    public static readonly SKColor StatusInput = SKColor.Parse("#818cf8");
    public static readonly SKColor StatusDone = SKColor.Parse("#34d399");
    public static readonly SKColor StatusStopped = SKColor.Parse("#8c92a6");
    public static readonly SKColor StatusError = SKColor.Parse("#ef4444");
    public static readonly SKColor StatusErrorSurface = SKColor.Parse("#2a161b");

    public static readonly SKColor StopButtonFill = SKColor.Parse("#be1d4c");
    public static readonly SKColor StopButtonHoverFill = SKColor.Parse("#d42457");
    public static readonly SKColor StopButtonDisabledFill = SKColor.Parse("#2a1b23");

    public static readonly SKColor MicRecordingFill = SKColor.Parse("#243b6b");
    public static readonly SKColor MicRecordingStroke = SKColor.Parse("#60a5fa");

    public static readonly SKColor UsageTrack = SKColor.Parse("#222230");
    public static readonly SKColor UsageFillAntigravity = SKColor.Parse("#a78bfa");
    public static readonly SKColor UsageFillClaude = SKColor.Parse("#f59e6c");
    public static readonly SKColor UsageFillCodex = SKColor.Parse("#94a3b8");
    public static readonly SKColor UsagePaceTick = SKColor.Parse("#e5e7eb");

    public static readonly SKColor PrimaryButtonFill = SKColor.Parse("#e4e4ec");
    public static readonly SKColor PrimaryButtonText = SKColor.Parse("#0d0d12");

    public static SKColor ParseHexOrDefault(string? hex, SKColor fallback)
    {
        if (!string.IsNullOrWhiteSpace(hex) && SKColor.TryParse(hex, out SKColor parsed))
        {
            return parsed;
        }

        return fallback;
    }

    public static SKColor WithAlpha(SKColor color, byte alpha) =>
        new(color.Red, color.Green, color.Blue, alpha);
}
