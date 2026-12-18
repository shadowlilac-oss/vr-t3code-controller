using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Drawer;

/// <summary>
/// Renders a pending UserInput question override in FIFO order.
/// Strictly obeys T3 Code's allowCustomAnswer rule: shows the voice mic button ONLY when
/// question.AllowCustomAnswer is true; choice-only questions never render a mic button.
/// </summary>
public static class QuestionOverrideRenderer
{
    public static void Draw(
        SKCanvas canvas,
        PendingInputItem item,
        int activeIndex,
        int totalPending,
        QuestionDraftState? draft,
        VoiceSessionState voice,
        bool voiceAvailable,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        ApprovalOverrideRenderer.DrawOverrideHeader(canvas, item, activeIndex, totalPending, T3Palette.StatusInput, hoveredZoneId, fonts, hitZones);

        if (item.Questions is null || item.Questions.Count == 0)
        {
            CanvasPrimitives.DrawCenteredText(canvas, "Waiting for question payload...", PanelMetrics.DrawerWidth * 0.5f, 320f, fonts.Body, T3Palette.TextMuted);
            return;
        }

        int qIndex = Math.Clamp(draft?.ActiveQuestionIndex ?? 0, 0, item.Questions.Count - 1);
        PendingQuestion question = item.Questions[qIndex];
        bool allowVoiceCustom = item.CanUseVoiceInput(qIndex);

        float contentLeft = 32f;
        float contentRight = allowVoiceCustom ? 1316f : PanelMetrics.DrawerWidth - 32f;

        // Multi-question step selector pills if > 1 question (68px tall VR targets)
        float promptTop = 112f;
        if (item.Questions.Count > 1)
        {
            float px = contentLeft;
            for (int i = 0; i < item.Questions.Count; i++)
            {
                PendingQuestion stepQ = item.Questions[i];
                bool isCurrent = i == qIndex;
                bool isAnswered = IsQuestionAnswered(stepQ, draft);
                string stepText = $"{i + 1}. {stepQ.Header}";
                float pillW = Math.Clamp(fonts.BodyMedium.MeasureText(stepText) + 46f, 176f, 360f);
                var pillRect = new SKRect(px, 110f, px + pillW, 178f);

                SKColor bg = isCurrent ? T3Palette.CardSelectedBackground : T3Palette.CardBackground;
                SKColor border = isCurrent
                    ? T3Palette.StatusInput
                    : isAnswered
                        ? T3Palette.StatusDone
                        : T3Palette.BorderStrong;
                CanvasPrimitives.DrawRoundedSurface(canvas, pillRect, 14f, bg, border, 1.7f);
                CanvasPrimitives.DrawCenteredText(
                    canvas,
                    TextWrapHelper.Ellipsize(stepText, fonts.BodyMedium, pillW - 24f),
                    pillRect.MidX,
                    pillRect.MidY,
                    fonts.BodyMedium,
                    isCurrent ? T3Palette.TextPrimary : T3Palette.TextSecondary);
                hitZones.RegisterRect($"q-step-{i}", HitActionKind.SelectQuestionStep, pillRect, item.RequestId, index: i);

                px = pillRect.Right + 14f;
            }

            promptTop = 194f;
        }

        // Question prompt text
        List<string> promptLines = TextWrapHelper.WrapLines(question.Prompt, fonts.Heading, contentRight - contentLeft, maxLines: 2);
        float py = promptTop + 22f;
        foreach (string line in promptLines)
        {
            CanvasPrimitives.DrawTextLeft(canvas, line, contentLeft, py, fonts.Heading, T3Palette.TextPrimary);
            py += 32f;
        }

        // Option buttons (large VR targets: 72-82px tall)
        IReadOnlyList<string> selectedLabels = draft is not null &&
                                               draft.SelectedOptionLabelsByQuestionId.TryGetValue(question.QuestionId, out IReadOnlyList<string>? sel)
            ? sel
            : Array.Empty<string>();

        float optY = py + 12f;
        int visibleOptions = Math.Min(4, question.Options.Count);
        float optH = visibleOptions >= 4 ? 72f : 80f;
        float optGap = 12f;

        for (int i = 0; i < visibleOptions; i++)
        {
            QuestionOption opt = question.Options[i];
            bool selected = selectedLabels.Contains(opt.Label, StringComparer.Ordinal);
            string zoneId = $"q-opt-{i}";
            var optRect = new SKRect(contentLeft, optY, contentRight, optY + optH);

            SKColor bg = selected
                ? T3Palette.WithAlpha(T3Palette.StatusInput, 42)
                : hoveredZoneId == zoneId
                    ? T3Palette.CardHoverBackground
                    : T3Palette.CardBackground;
            SKColor border = selected ? T3Palette.StatusInput : T3Palette.BorderSubtle;
            CanvasPrimitives.DrawRoundedSurface(canvas, optRect, 12f, bg, border, selected ? 2f : 1.4f);

            DrawSelectionIndicator(canvas, optRect.Left + 28f, optRect.MidY, question.MultiSelect, selected);

            if (string.IsNullOrWhiteSpace(opt.Description))
            {
                string label = TextWrapHelper.Ellipsize(opt.Label, fonts.BodyMedium, optRect.Width - 74f);
                CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, label, optRect.Left + 56f, optRect.MidY, fonts.BodyMedium, T3Palette.TextPrimary);
            }
            else
            {
                string label = TextWrapHelper.Ellipsize(opt.Label, fonts.BodyMedium, optRect.Width - 74f);
                string desc = TextWrapHelper.Ellipsize(opt.Description, fonts.Small, optRect.Width - 74f);
                CanvasPrimitives.DrawTextLeft(canvas, label, optRect.Left + 56f, optRect.Top + 30f, fonts.BodyMedium, T3Palette.TextPrimary);
                CanvasPrimitives.DrawTextLeft(canvas, desc, optRect.Left + 56f, optRect.Top + 56f, fonts.Small, T3Palette.TextMuted);
            }

            hitZones.RegisterRect(zoneId, HitActionKind.ToggleQuestionOption, optRect, opt.Label, index: qIndex);
            optY += optH + optGap;
        }

        // Custom answer readout + right-rail mic ONLY when allowCustomAnswer is true
        if (allowVoiceCustom)
        {
            string customText = string.Empty;
            if (draft is not null && draft.CustomAnswerByQuestionId.TryGetValue(question.QuestionId, out string? savedCustom))
            {
                customText = savedCustom;
            }

            if (voice.State is VoiceCaptureState.Recording or VoiceCaptureState.Transcribing &&
                !string.IsNullOrWhiteSpace(voice.CombinedTranscript))
            {
                customText = voice.CombinedTranscript;
            }

            if (!string.IsNullOrWhiteSpace(customText))
            {
                var customBox = new SKRect(contentLeft, 548f, contentRight - 256f, 632f);
                CanvasPrimitives.DrawRoundedSurface(canvas, customBox, 14f, T3Palette.ElevatedSurface, T3Palette.StatusInput, 1.6f);
                string clipped = TextWrapHelper.Ellipsize($"Custom: {customText}", fonts.Body, customBox.Width - 28f);
                CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, customBox.Left + 16f, customBox.MidY, fonts.Body, T3Palette.TextPrimary);
            }

            RightRailRenderer.DrawMicCircle(
                canvas,
                PanelMetrics.RightRailCenterX,
                348f,
                PanelMetrics.ActionCircleRadius,
                voice,
                voiceAvailable,
                hoveredZoneId == "rail-voice",
                hitZones);
            CanvasPrimitives.DrawCenteredText(
                canvas,
                "Custom answer",
                PanelMetrics.RightRailCenterX,
                348f + PanelMetrics.ActionCircleRadius + 28f,
                fonts.Badge,
                T3Palette.TextMuted);
        }

        // Submit / Next VR button (240x84)
        bool allComplete = OverlayStateReducer.BuildQuestionAnswersIfComplete(item, draft) is not null;
        bool hasNextUnanswered = item.Questions.Count > 1 && qIndex < item.Questions.Count - 1 && !allComplete;
        string submitLabel = hasNextUnanswered ? "Next" : "Submit";
        var submitRect = new SKRect(contentRight - 240f, 548f, contentRight, 632f);

        bool canTapSubmit = hasNextUnanswered || allComplete;
        SKColor submitFill = !canTapSubmit
            ? T3Palette.CardBackground
            : hoveredZoneId == "q-submit"
                ? SKColors.White
                : T3Palette.PrimaryButtonFill;
        SKColor submitText = canTapSubmit ? T3Palette.PrimaryButtonText : T3Palette.TextMuted;
        CanvasPrimitives.DrawRoundedSurface(canvas, submitRect, 14f, submitFill, canTapSubmit ? null : T3Palette.BorderSubtle, 1.4f);
        CanvasPrimitives.DrawCenteredText(canvas, submitLabel, submitRect.MidX, submitRect.MidY, fonts.Heading, submitText);

        if (canTapSubmit)
        {
            if (hasNextUnanswered)
            {
                hitZones.RegisterRect("q-submit", HitActionKind.SelectQuestionStep, submitRect, item.RequestId, index: qIndex + 1);
            }
            else
            {
                hitZones.RegisterRect("q-submit", HitActionKind.SubmitQuestionAnswers, submitRect, item.RequestId);
            }
        }
    }

    private static bool IsQuestionAnswered(PendingQuestion q, QuestionDraftState? draft)
    {
        if (draft is null)
        {
            return false;
        }

        if (draft.CustomAnswerByQuestionId.TryGetValue(q.QuestionId, out string? custom) && !string.IsNullOrWhiteSpace(custom))
        {
            return true;
        }

        return draft.SelectedOptionLabelsByQuestionId.TryGetValue(q.QuestionId, out IReadOnlyList<string>? sel) && sel.Count > 0;
    }

    private static void DrawSelectionIndicator(SKCanvas canvas, float cx, float cy, bool multiSelect, bool selected)
    {
        if (multiSelect)
        {
            var box = new SKRect(cx - 11f, cy - 11f, cx + 11f, cy + 11f);
            CanvasPrimitives.DrawRoundedSurface(
                canvas,
                box,
                4f,
                selected ? T3Palette.StatusInput : SKColors.Transparent,
                selected ? T3Palette.StatusInput : T3Palette.BorderStrong,
                2f);
            if (selected)
            {
                using var check = new SKPaint
                {
                    Color = SKColors.White,
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 2.6f,
                    StrokeCap = SKStrokeCap.Round,
                    StrokeJoin = SKStrokeJoin.Round,
                };
                using var path = new SKPath();
                path.MoveTo(cx - 5f, cy);
                path.LineTo(cx - 1f, cy + 4.5f);
                path.LineTo(cx + 6f, cy - 4.5f);
                canvas.DrawPath(path, check);
            }

            return;
        }

        using var ring = new SKPaint
        {
            Color = selected ? T3Palette.StatusInput : T3Palette.BorderStrong,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.2f,
        };
        canvas.DrawCircle(cx, cy, 11f, ring);

        if (selected)
        {
            using var dot = new SKPaint { Color = T3Palette.StatusInput, IsAntialias = true };
            canvas.DrawCircle(cx, cy, 5.5f, dot);
        }
    }
}
