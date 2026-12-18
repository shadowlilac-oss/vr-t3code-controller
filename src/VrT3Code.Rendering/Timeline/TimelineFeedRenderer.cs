using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Timeline;

/// <summary>
/// Renders the scrollable thread feed directly on the drawer surface (zero empty nested black box or bottom padding)
/// and draws the floating jump-to-bottom button when scrolled up from the live edge.
/// </summary>
public static class TimelineFeedRenderer
{
    public static float Render(
        SKCanvas canvas,
        ThreadDetail? detail,
        OverlayUiState uiState,
        SKRect viewport,
        float scrollOffsetPx,
        bool showJumpToBottom,
        string? hoveredZoneId,
        DateTimeOffset now,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        if (detail is null || detail.Turns.Count == 0)
        {
            CanvasPrimitives.DrawCenteredText(
                canvas,
                "No messages yet. Tap the microphone to dictate.",
                viewport.MidX,
                viewport.MidY,
                fonts.Body,
                T3Palette.TextMuted);
            return viewport.Height;
        }

        MeasuredTimeline measured = TimelineMeasurer.Measure(detail, uiState, viewport.Width - 16f, now, fonts);

        canvas.Save();
        canvas.ClipRect(viewport);

        float y = viewport.Top + 10f - scrollOffsetPx;
        float rowLeft = viewport.Left + 4f;
        float rowWidth = viewport.Width - 16f;

        foreach (MeasuredTimelineRow row in measured.Rows)
        {
            var rowRect = new SKRect(rowLeft, y, rowLeft + rowWidth, y + row.Height);
            if (rowRect.Bottom >= viewport.Top - 20f && rowRect.Top <= viewport.Bottom + 20f)
            {
                DrawRow(canvas, row, rowRect, viewport, hoveredZoneId, nowMs, fonts, hitZones);
            }

            y += row.Height + TimelineMeasurer.RowGap;
        }

        if (scrollOffsetPx > 2f)
        {
            var topFade = new SKRect(viewport.Left, viewport.Top, viewport.Right - 10f, viewport.Top + 26f);
            using var topShader = SKShader.CreateLinearGradient(
                new SKPoint(0f, topFade.Top),
                new SKPoint(0f, topFade.Bottom),
                new[] { T3Palette.PanelBackground, T3Palette.WithAlpha(T3Palette.PanelBackground, 0) },
                SKShaderTileMode.Clamp);
            using var topPaint = new SKPaint { Shader = topShader };
            canvas.DrawRect(topFade, topPaint);
        }

        canvas.Restore();

        // Thin vertical scrollbar indicator when content overflows
        if (measured.TotalHeight > viewport.Height + 4f)
        {
            DrawScrollbar(canvas, viewport, measured.TotalHeight, scrollOffsetPx);
        }

        // VR-sized jump-to-bottom floating circle (84x84) when user scrolled up
        if (showJumpToBottom)
        {
            float jumpR = 42f;
            float cx = viewport.Right - 54f;
            float cy = viewport.Bottom - 50f;
            SKColor fill = hoveredZoneId == "feed-jump-bottom" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
            using var fillPaint = new SKPaint { Color = fill, IsAntialias = true };
            canvas.DrawCircle(cx, cy, jumpR, fillPaint);

            using var strokePaint = new SKPaint
            {
                Color = T3Palette.BorderStrong,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.8f,
            };
            canvas.DrawCircle(cx, cy, jumpR, strokePaint);
            VectorIcons.DrawDownArrow(canvas, cx, cy, 14f, T3Palette.TextPrimary);

            hitZones.RegisterCircle("feed-jump-bottom", HitActionKind.JumpToFeedBottom, cx, cy, jumpR);
        }

        return measured.TotalHeight;
    }

    private static void DrawRow(
        SKCanvas canvas,
        MeasuredTimelineRow row,
        SKRect rowRect,
        SKRect viewport,
        string? hoveredZoneId,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        switch (row.Kind)
        {
            case MeasuredRowKind.UserBubble:
                DrawUserBubble(canvas, row, rowRect, fonts);
                break;

            case MeasuredRowKind.TurnFoldHeader:
                TurnHeaderRenderer.Draw(canvas, row, rowRect, viewport, hoveredZoneId == $"turn-{row.TargetId}", fonts, hitZones);
                break;

            case MeasuredRowKind.Reasoning:
                DrawReasoning(canvas, row, rowRect, fonts);
                break;

            case MeasuredRowKind.ToolGroup:
                ToolGroupRowRenderer.Draw(canvas, row, rowRect, viewport, hoveredZoneId == $"entry-{row.TargetId}", fonts, hitZones);
                break;

            case MeasuredRowKind.LiveTool:
                DrawLiveTool(canvas, row, rowRect, nowMs, fonts);
                break;

            case MeasuredRowKind.TaskList:
                TaskListRowRenderer.Draw(canvas, row, rowRect, viewport, hoveredZoneId == $"entry-{row.TargetId}", fonts, hitZones);
                break;

            case MeasuredRowKind.AssistantChunk:
                AssistantBlockRenderer.Draw(canvas, row, rowRect, nowMs, fonts);
                break;

            case MeasuredRowKind.ApprovalOutcome:
                CanvasPrimitives.DrawRoundedSurface(canvas, rowRect, 10f, T3Palette.CardBackground, T3Palette.BorderSubtle, 1f);
                CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, row.Label ?? string.Empty, rowRect.Left + 16f, rowRect.MidY, fonts.SmallMedium, T3Palette.TextSecondary);
                break;

            case MeasuredRowKind.SystemNotice:
                SKColor bg = row.IsError ? T3Palette.StatusErrorSurface : T3Palette.CardBackground;
                SKColor text = row.IsError ? T3Palette.StatusError : T3Palette.StatusStopped;
                CanvasPrimitives.DrawRoundedSurface(canvas, rowRect, 10f, bg, T3Palette.BorderSubtle, 1f);
                CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, row.Label ?? string.Empty, rowRect.Left + 16f, rowRect.MidY, fonts.SmallMedium, text);
                break;
        }
    }

    private static void DrawUserBubble(SKCanvas canvas, MeasuredTimelineRow row, SKRect rowRect, T3Fonts fonts)
    {
        IReadOnlyList<string> lines = row.PlainLines ?? Array.Empty<string>();
        float widest = 0f;
        foreach (string line in lines)
        {
            widest = Math.Max(widest, fonts.Body.MeasureText(line));
        }

        float tagW = row.IsSteered ? 96f : 0f;
        float bubbleW = Math.Clamp(widest + tagW + 36f, 140f, rowRect.Width * 0.84f);
        var bubble = new SKRect(rowRect.Right - bubbleW, rowRect.Top, rowRect.Right, rowRect.Bottom);
        SKColor border = row.IsSteered ? T3Palette.StatusInput : T3Palette.BorderSubtle;
        CanvasPrimitives.DrawRoundedSurface(canvas, bubble, 14f, T3Palette.UserBubbleBackground, border, 1.3f);

        float textLeft = bubble.Left + 18f;
        if (row.IsSteered)
        {
            var tag = new SKRect(textLeft, bubble.Top + 10f, textLeft + 84f, bubble.Top + 34f);
            CanvasPrimitives.DrawRoundedSurface(canvas, tag, 7f, T3Palette.WithAlpha(T3Palette.StatusInput, 45));
            CanvasPrimitives.DrawCenteredText(canvas, "Steered", tag.MidX, tag.MidY, fonts.Badge, T3Palette.StatusInput);
            textLeft = tag.Right + 10f;
        }

        float lineY = bubble.Top + 30f;
        foreach (string line in lines)
        {
            CanvasPrimitives.DrawTextLeft(canvas, line, textLeft, lineY, fonts.Body, T3Palette.TextPrimary);
            lineY += 30f;
        }
    }

    private static void DrawReasoning(SKCanvas canvas, MeasuredTimelineRow row, SKRect rowRect, T3Fonts fonts)
    {
        VectorIcons.DrawBrain(canvas, rowRect.Left + 20f, rowRect.Top + 18f, 9f, T3Palette.TextMuted);
        if (row.PlainLines is null)
        {
            return;
        }

        float y = rowRect.Top + 23f;
        foreach (string line in row.PlainLines)
        {
            CanvasPrimitives.DrawTextLeft(canvas, line, rowRect.Left + 42f, y, fonts.Small, T3Palette.TextMuted);
            y += 26f;
        }
    }

    private static void DrawLiveTool(SKCanvas canvas, MeasuredTimelineRow row, SKRect rowRect, long nowMs, T3Fonts fonts)
    {
        VectorIcons.DrawDashedSpinner(canvas, rowRect.Left + 20f, rowRect.MidY, 9f, T3Palette.StatusWorking, nowMs);
        string text = TextWrapHelper.Ellipsize(row.Label ?? "Running...", fonts.MonoSmall, rowRect.Width - 52f);
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, text, rowRect.Left + 42f, rowRect.MidY, fonts.MonoSmall, T3Palette.TextSecondary);
    }

    private static void DrawScrollbar(SKCanvas canvas, SKRect viewport, float totalHeight, float scrollOffset)
    {
        float trackX = viewport.Right - 5f;
        var track = new SKRect(trackX, viewport.Top + 6f, trackX + 4f, viewport.Bottom - 6f);
        CanvasPrimitives.DrawRoundedSurface(canvas, track, 2f, T3Palette.UsageTrack);

        float ratio = Math.Clamp(viewport.Height / totalHeight, 0.12f, 1f);
        float thumbH = track.Height * ratio;
        float maxScroll = Math.Max(1f, totalHeight - viewport.Height);
        float thumbY = track.Top + ((track.Height - thumbH) * Math.Clamp(scrollOffset / maxScroll, 0f, 1f));
        var thumb = new SKRect(track.Left, thumbY, track.Right, thumbY + thumbH);
        CanvasPrimitives.DrawRoundedSurface(canvas, thumb, 2f, T3Palette.BorderSelected);
    }
}
