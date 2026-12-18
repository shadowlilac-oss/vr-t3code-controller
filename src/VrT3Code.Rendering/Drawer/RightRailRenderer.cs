using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Drawer;

/// <summary>
/// Draws the right-hand VR action rail: half-sized circular STT mic button (R=62)
/// and the same-sized crimson Stop circle (#be1d4c with white rounded square) directly underneath.
/// </summary>
public static class RightRailRenderer
{
    public static void DrawVoiceAndStopButtons(
        SKCanvas canvas,
        VoiceSessionState voice,
        bool canStop,
        bool showStopButton,
        bool voiceAvailable,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        float cx = PanelMetrics.RightRailCenterX;
        float r = PanelMetrics.ActionCircleRadius;
        float micY = showStopButton ? PanelMetrics.MicButtonCenterY : 316f;

        DrawMicCircle(canvas, cx, micY, r, voice, voiceAvailable, hoveredZoneId == "rail-voice", hitZones);

        if (showStopButton)
        {
            DrawStopCircle(canvas, cx, PanelMetrics.StopButtonCenterY, r, canStop, hoveredZoneId == "rail-stop", hitZones);
        }

        if (voice.State == VoiceCaptureState.Recording)
        {
            CanvasPrimitives.DrawCenteredText(canvas, "Tap to send", cx, micY + r + 24f, fonts.Badge, T3Palette.TextSecondary);
        }
        else if (voice.State == VoiceCaptureState.Transcribing)
        {
            CanvasPrimitives.DrawCenteredText(canvas, "Transcribing", cx, micY + r + 24f, fonts.Badge, T3Palette.TextSecondary);
        }
    }

    public static void DrawMicCircle(
        SKCanvas canvas,
        float cx,
        float cy,
        float radius,
        VoiceSessionState voice,
        bool voiceAvailable,
        bool isHovered,
        HitZoneRegistry hitZones)
    {
        bool isRecording = voice.State is VoiceCaptureState.Recording or VoiceCaptureState.Connecting;
        bool isTranscribing = voice.State == VoiceCaptureState.Transcribing;

        SKColor fill = isRecording
            ? T3Palette.MicRecordingFill
            : isHovered && voiceAvailable
                ? T3Palette.CardHoverBackground
                : T3Palette.CardBackground;
        SKColor stroke = isRecording
            ? T3Palette.MicRecordingStroke
            : isHovered && voiceAvailable
                ? T3Palette.BorderSelected
                : T3Palette.BorderStrong;

        using var fillPaint = new SKPaint { Color = fill, IsAntialias = true };
        canvas.DrawCircle(cx, cy, radius, fillPaint);

        using var strokePaint = new SKPaint
        {
            Color = stroke,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = isRecording ? 2.8f : 1.8f,
        };
        canvas.DrawCircle(cx, cy, radius, strokePaint);

        // Smooth audio input level ring (restrained, never blinking)
        if (isRecording && voice.InputLevel > 0.02f)
        {
            float sweep = Math.Clamp(voice.InputLevel, 0.05f, 1f) * 360f;
            using var levelPaint = new SKPaint
            {
                Color = T3Palette.StatusWorking,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 4f,
                StrokeCap = SKStrokeCap.Round,
            };
            var arcRect = new SKRect(cx - radius - 5f, cy - radius - 5f, cx + radius + 5f, cy + radius + 5f);
            canvas.DrawArc(arcRect, -90f, sweep, false, levelPaint);
        }

        SKColor iconColor = !voiceAvailable
            ? T3Palette.TextMuted
            : isTranscribing
                ? T3Palette.TextSecondary
                : T3Palette.TextPrimary;

        VectorIcons.DrawMicrophone(canvas, cx, cy, 1.05f, iconColor);

        if (voiceAvailable || isRecording)
        {
            hitZones.RegisterCircle("rail-voice", HitActionKind.ToggleVoiceRecord, cx, cy, radius);
        }
    }

    public static void DrawStopCircle(
        SKCanvas canvas,
        float cx,
        float cy,
        float radius,
        bool enabled,
        bool isHovered,
        HitZoneRegistry hitZones)
    {
        SKColor fill = !enabled
            ? T3Palette.StopButtonDisabledFill
            : isHovered
                ? T3Palette.StopButtonHoverFill
                : T3Palette.StopButtonFill;

        using var fillPaint = new SKPaint { Color = fill, IsAntialias = true };
        canvas.DrawCircle(cx, cy, radius, fillPaint);

        if (!enabled)
        {
            using var border = new SKPaint
            {
                Color = T3Palette.BorderSubtle,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.5f,
            };
            canvas.DrawCircle(cx, cy, radius, border);
        }

        // Crisp white rounded square matching T3 Code's red stop circle
        float sqHalf = radius * 0.27f;
        var squareRect = new SKRect(cx - sqHalf, cy - sqHalf, cx + sqHalf, cy + sqHalf);
        SKColor sqColor = enabled ? SKColors.White : T3Palette.TextMuted;
        CanvasPrimitives.DrawRoundedSurface(canvas, squareRect, 5f, sqColor);

        if (enabled)
        {
            hitZones.RegisterCircle("rail-stop", HitActionKind.StopActiveRun, cx, cy, radius);
        }
    }

    public static void DrawLiveVoiceBannerIfActive(
        SKCanvas canvas,
        VoiceSessionState voice,
        SKRect feedArea,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        if (voice.State == VoiceCaptureState.Idle)
        {
            return;
        }

        float bannerH = 74f;
        var bannerRect = new SKRect(feedArea.Left, feedArea.Bottom - bannerH, feedArea.Right - 8f, feedArea.Bottom);
        SKColor border = voice.State == VoiceCaptureState.Error ? T3Palette.StatusError : T3Palette.MicRecordingStroke;
        CanvasPrimitives.DrawRoundedSurface(canvas, bannerRect, 14f, T3Palette.ElevatedSurface, border, 1.6f);

        string display = voice.State switch
        {
            VoiceCaptureState.Connecting => "Connecting to T3 Code voice...",
            VoiceCaptureState.Transcribing => "Finalizing transcript...",
            VoiceCaptureState.Error => voice.ErrorMessage ?? "Voice capture error",
            _ => string.IsNullOrWhiteSpace(voice.CombinedTranscript)
                ? "Listening via T3 Code voice..."
                : voice.CombinedTranscript,
        };

        float cancelW = 112f;
        float cancelH = 48f;
        var cancelRect = new SKRect(bannerRect.Right - 14f - cancelW, bannerRect.MidY - (cancelH * 0.5f), bannerRect.Right - 14f, bannerRect.MidY + (cancelH * 0.5f));

        string clipped = TextWrapHelper.Ellipsize(display, fonts.Body, cancelRect.Left - bannerRect.Left - 32f);
        SKColor textColor = voice.State == VoiceCaptureState.Error ? T3Palette.StatusError : T3Palette.TextPrimary;
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, bannerRect.Left + 18f, bannerRect.MidY, fonts.Body, textColor);

        SKColor cancelBg = hoveredZoneId == "voice-cancel" ? T3Palette.CardHoverBackground : T3Palette.CardBackground;
        CanvasPrimitives.DrawRoundedSurface(canvas, cancelRect, 10f, cancelBg, T3Palette.BorderStrong, 1.4f);
        CanvasPrimitives.DrawCenteredText(canvas, "Cancel", cancelRect.MidX, cancelRect.MidY, fonts.SmallMedium, T3Palette.TextPrimary);
        hitZones.RegisterRect("voice-cancel", HitActionKind.CancelVoiceRecord, cancelRect);
    }
}
