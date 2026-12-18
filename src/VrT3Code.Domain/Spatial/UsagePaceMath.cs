using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.Spatial;

public readonly record struct UsageBarMetrics(
    float FillFraction,
    float? PaceFraction,
    string PercentLabel,
    string ResetLabel);

public static class UsagePaceMath
{
    public static UsageBarMetrics Compute(UsageLimitWindow window, DateTimeOffset now)
    {
        float fill = (float)Math.Clamp(window.UsedPercent / 100.0, 0.0, 1.0);
        float? pace = null;

        if (window.PacePercent.HasValue)
        {
            pace = (float)Math.Clamp(window.PacePercent.Value / 100.0, 0.0, 1.0);
        }
        else if (window.ResetsAt.HasValue && window.WindowDuration.HasValue && window.WindowDuration.Value > TimeSpan.Zero)
        {
            TimeSpan remaining = window.ResetsAt.Value - now;
            double elapsed = (window.WindowDuration.Value - remaining).TotalSeconds;
            double fraction = elapsed / window.WindowDuration.Value.TotalSeconds;
            pace = (float)Math.Clamp(fraction, 0.0, 1.0);
        }

        string percentText = $"{(int)Math.Round(Math.Clamp(window.UsedPercent, 0.0, 100.0))}%";
        string resetText = !string.IsNullOrWhiteSpace(window.ResetTextOverride)
            ? window.ResetTextOverride
            : window.ResetsAt.HasValue
                ? DurationFormatter.FormatResetCountdown(window.ResetsAt.Value - now)
                : string.Empty;

        return new UsageBarMetrics(fill, pace, percentText, resetText);
    }
}
