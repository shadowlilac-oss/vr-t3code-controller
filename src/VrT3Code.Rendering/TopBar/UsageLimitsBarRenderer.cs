using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

/// <summary>
/// Renders T3 Code's compact 2-row provider usage-limit progress bars directly beneath the thread strip,
/// complete with transparent-gap pace tick marks and an Active/Pinned mode toggle pill.
/// </summary>
public static class UsageLimitsBarRenderer
{
    public static void Draw(
        SKCanvas canvas,
        ProviderUsageSnapshot? usage,
        UsageLimitsMode mode,
        bool isToggleHovered,
        DateTimeOffset now,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        float toggleW = 114f;
        float toggleH = 44f;
        var toggleRect = new SKRect(
            PanelMetrics.TopBarWidth - 26f - toggleW,
            PanelMetrics.UsageSectionTop + 26f,
            PanelMetrics.TopBarWidth - 26f,
            PanelMetrics.UsageSectionTop + 26f + toggleH);

        SKColor pillBg = isToggleHovered ? T3Palette.CardHoverBackground : T3Palette.CardBackground;
        SKColor pillBorder = mode == UsageLimitsMode.Pinned ? T3Palette.BorderSelected : T3Palette.BorderSubtle;
        CanvasPrimitives.DrawRoundedSurface(canvas, toggleRect, 11f, pillBg, pillBorder, 1.4f);
        CanvasPrimitives.DrawCenteredText(
            canvas,
            mode == UsageLimitsMode.Pinned ? "Pinned" : "Active",
            toggleRect.MidX,
            toggleRect.MidY,
            fonts.SmallMedium,
            mode == UsageLimitsMode.Pinned ? T3Palette.TextPrimary : T3Palette.TextSecondary);

        hitZones.RegisterRect("limits-mode-toggle", HitActionKind.ToggleLimitsMode, toggleRect);

        if (usage is null || usage.Windows.Count == 0)
        {
            CanvasPrimitives.DrawVerticallyCenteredLeftText(
                canvas,
                "Usage limits unavailable from T3 Code server",
                36f,
                PanelMetrics.UsageSectionTop + 48f,
                fonts.Small,
                T3Palette.TextMuted);
            return;
        }

        SKColor fillColor = ProviderLogoDrawer.UsageFillColor(usage.Provider);
        int rowsToDraw = Math.Min(2, usage.Windows.Count);

        for (int i = 0; i < rowsToDraw; i++)
        {
            UsageLimitWindow window = usage.Windows[i];
            UsageBarMetrics metrics = UsagePaceMath.Compute(window, now);
            float rowCenterY = PanelMetrics.UsageSectionTop + 22f + (i * PanelMetrics.UsageRowHeight);

            ProviderLogoDrawer.Draw(canvas, usage.Provider, 46f, rowCenterY, 22f);
            CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, window.Label, 72f, rowCenterY, fonts.SmallMedium, T3Palette.TextSecondary);

            float trackLeft = 178f;
            float trackRight = toggleRect.Left - 196f;
            float trackH = 12f;
            var trackRect = new SKRect(trackLeft, rowCenterY - (trackH * 0.5f), trackRight, rowCenterY + (trackH * 0.5f));
            CanvasPrimitives.DrawRoundedSurface(canvas, trackRect, trackH * 0.5f, T3Palette.UsageTrack);

            float fillW = Math.Max(0f, trackRect.Width * metrics.FillFraction);
            if (fillW > 2f)
            {
                var fillRect = new SKRect(trackRect.Left, trackRect.Top, trackRect.Left + fillW, trackRect.Bottom);
                CanvasPrimitives.DrawRoundedSurface(canvas, fillRect, trackH * 0.5f, fillColor);
            }

            if (metrics.PaceFraction.HasValue)
            {
                float tickX = trackRect.Left + (trackRect.Width * metrics.PaceFraction.Value);
                // Transparent gap matching T3 Code's pace tick design
                using var gapPaint = new SKPaint
                {
                    Color = T3Palette.PanelBackground,
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill,
                };
                canvas.DrawRect(tickX - 4f, trackRect.Top - 2f, 8f, trackRect.Height + 4f, gapPaint);

                using var tickPaint = new SKPaint
                {
                    Color = T3Palette.UsagePaceTick,
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 2.4f,
                    StrokeCap = SKStrokeCap.Round,
                };
                canvas.DrawLine(tickX, trackRect.Top - 5f, tickX, trackRect.Bottom + 5f, tickPaint);
            }

            CanvasPrimitives.DrawTextRight(canvas, metrics.PercentLabel, toggleRect.Left - 118f, rowCenterY + 6.5f, fonts.SmallMedium, T3Palette.TextPrimary);
            CanvasPrimitives.DrawTextRight(canvas, metrics.ResetLabel, toggleRect.Left - 20f, rowCenterY + 6.5f, fonts.Small, T3Palette.TextMuted);
        }
    }
}
