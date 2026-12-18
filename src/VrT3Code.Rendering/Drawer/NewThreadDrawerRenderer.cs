using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Drawer;

/// <summary>
/// Renders the (+) New Thread drawer with VR-sized Environment, Project, and Provider pill selectors,
/// voice dictation prompt draft box, and right-rail STT microphone button.
/// </summary>
public static class NewThreadDrawerRenderer
{
    public static void Draw(
        SKCanvas canvas,
        BackendSnapshot snapshot,
        OverlayUiState uiState,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        // Header
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, "New Thread", 32f, 40f, fonts.TitleLarge, T3Palette.TextPrimary);
        var closeRect = new SKRect(PanelMetrics.DrawerWidth - 28f - 58f, 14f, PanelMetrics.DrawerWidth - 28f, 66f);
        SKColor closeBg = hoveredZoneId == "drawer-close" ? T3Palette.CardHoverBackground : T3Palette.CardBackground;
        CanvasPrimitives.DrawRoundedSurface(canvas, closeRect, 12f, closeBg, T3Palette.BorderStrong, 1.5f);
        VectorIcons.DrawCloseX(canvas, closeRect.MidX, closeRect.MidY, 10f, T3Palette.TextPrimary, 2.8f);
        hitZones.RegisterRect("drawer-close", HitActionKind.CloseDrawer, closeRect);

        using var sep = new SKPaint { Color = T3Palette.BorderSubtle, StrokeWidth = 1.2f };
        canvas.DrawLine(24f, 76f, PanelMetrics.DrawerWidth - 24f, 76f, sep);

        NewThreadDraftState draft = uiState.NewThreadDraft;
        float left = 32f;
        float pillsRight = 1316f;

        // Row 1: Environment pills
        DrawPillRow(
            canvas,
            "Environment",
            left,
            96f,
            pillsRight,
            snapshot.Environments.Select(e => (e.EnvironmentId, e.Name, e.EnvironmentId == draft.SelectedEnvironmentId)).ToArray(),
            HitActionKind.SelectNewThreadEnv,
            "nt-env",
            hoveredZoneId,
            fonts,
            hitZones);

        // Row 2: Project pills (filtered by selected environment)
        var projects = snapshot.Projects
            .Where(p => draft.SelectedEnvironmentId is null || p.EnvironmentId == draft.SelectedEnvironmentId)
            .ToArray();
        if (projects.Length == 0)
        {
            projects = snapshot.Projects.ToArray();
        }

        DrawPillRow(
            canvas,
            "Project",
            left,
            174f,
            pillsRight,
            projects.Select(p => (p.ProjectId, p.Name, p.ProjectId == draft.SelectedProjectId)).ToArray(),
            HitActionKind.SelectNewThreadProject,
            "nt-proj",
            hoveredZoneId,
            fonts,
            hitZones);

        // Row 3: Provider pills
        var providers = snapshot.Providers.Count > 0
            ? snapshot.Providers
            : new[]
            {
                new ProviderSummary(ProviderKind.Antigravity, "antigravity", "Antigravity", string.Empty, true),
                new ProviderSummary(ProviderKind.ClaudeAgent, "claudeAgent", "Claude", string.Empty, true),
                new ProviderSummary(ProviderKind.Codex, "codex", "Codex", string.Empty, true),
            };

        DrawPillRow(
            canvas,
            "Provider",
            left,
            252f,
            pillsRight,
            providers.Select(p => (ProviderKindParser.ToProtocolId(p.Kind), p.DisplayName, p.Kind == draft.SelectedProvider)).ToArray(),
            HitActionKind.SelectNewThreadProvider,
            "nt-prov",
            hoveredZoneId,
            fonts,
            hitZones);

        // Voice draft box
        var draftBox = new SKRect(left, 336f, pillsRight, 492f);
        CanvasPrimitives.DrawRoundedSurface(canvas, draftBox, 14f, T3Palette.CardBackground, T3Palette.BorderSubtle, 1.5f);

        string displayPrompt = uiState.VoiceSession.State is VoiceCaptureState.Recording or VoiceCaptureState.Transcribing &&
                               !string.IsNullOrWhiteSpace(uiState.VoiceSession.CombinedTranscript)
            ? uiState.VoiceSession.CombinedTranscript
            : draft.PromptText;

        if (string.IsNullOrWhiteSpace(displayPrompt))
        {
            CanvasPrimitives.DrawVerticallyCenteredLeftText(
                canvas,
                "Tap the microphone on the right to dictate your first message.",
                draftBox.Left + 22f,
                draftBox.MidY,
                fonts.Body,
                T3Palette.TextMuted);
        }
        else
        {
            List<string> lines = TextWrapHelper.WrapLines(displayPrompt, fonts.Body, draftBox.Width - 44f, maxLines: 4);
            float ty = draftBox.Top + 38f;
            foreach (string line in lines)
            {
                CanvasPrimitives.DrawTextLeft(canvas, line, draftBox.Left + 22f, ty, fonts.Body, T3Palette.TextPrimary);
                ty += 31f;
            }
        }

        // Bottom Clear + Launch buttons
        bool canLaunch = !string.IsNullOrWhiteSpace(draft.PromptText) && draft.SelectedProjectId is not null;
        var clearRect = new SKRect(left, 514f, left + 168f, 588f);
        SKColor clearBg = hoveredZoneId == "nt-clear" ? T3Palette.CardHoverBackground : T3Palette.CardBackground;
        CanvasPrimitives.DrawRoundedSurface(canvas, clearRect, 14f, clearBg, T3Palette.BorderStrong, 1.5f);
        CanvasPrimitives.DrawCenteredText(canvas, "Clear", clearRect.MidX, clearRect.MidY, fonts.Heading, T3Palette.TextSecondary);
        hitZones.RegisterRect("nt-clear", HitActionKind.ClearNewThreadPrompt, clearRect);

        var launchRect = new SKRect(pillsRight - 260f, 514f, pillsRight, 588f);
        SKColor launchBg = !canLaunch
            ? T3Palette.CardBackground
            : hoveredZoneId == "nt-launch"
                ? SKColors.White
                : T3Palette.PrimaryButtonFill;
        CanvasPrimitives.DrawRoundedSurface(canvas, launchRect, 14f, launchBg, canLaunch ? null : T3Palette.BorderSubtle, 1.5f);
        CanvasPrimitives.DrawCenteredText(canvas, "Launch Thread", launchRect.MidX, launchRect.MidY, fonts.Heading, canLaunch ? T3Palette.PrimaryButtonText : T3Palette.TextMuted);
        if (canLaunch)
        {
            hitZones.RegisterRect("nt-launch", HitActionKind.LaunchNewThread, launchRect);
        }

        // Right rail mic button (no Stop button in New Thread drawer)
        RightRailRenderer.DrawVoiceAndStopButtons(
            canvas,
            uiState.VoiceSession,
            canStop: false,
            showStopButton: false,
            voiceAvailable: snapshot.VoiceStatus.Available,
            hoveredZoneId: hoveredZoneId,
            fonts: fonts,
            hitZones: hitZones);
    }

    private static void DrawPillRow(
        SKCanvas canvas,
        string rowLabel,
        float left,
        float top,
        float right,
        (string Id, string Label, bool Selected)[] options,
        HitActionKind action,
        string idPrefix,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        float midY = top + 28f;
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, rowLabel, left, midY, fonts.SmallMedium, T3Palette.TextMuted);

        float x = left + 158f;
        for (int i = 0; i < options.Length; i++)
        {
            var opt = options[i];
            float w = Math.Clamp(fonts.BodyMedium.MeasureText(opt.Label) + 42f, 124f, 260f);
            if (x + w > right)
            {
                break;
            }

            string zoneId = $"{idPrefix}-{opt.Id}";
            var rect = new SKRect(x, top, x + w, top + 56f);
            SKColor bg = opt.Selected
                ? T3Palette.CardSelectedBackground
                : hoveredZoneId == zoneId
                    ? T3Palette.CardHoverBackground
                    : T3Palette.CardBackground;
            SKColor border = opt.Selected ? T3Palette.BorderSelected : T3Palette.BorderSubtle;
            CanvasPrimitives.DrawRoundedSurface(canvas, rect, 12f, bg, border, opt.Selected ? 2f : 1.4f);

            string clipped = TextWrapHelper.Ellipsize(opt.Label, fonts.BodyMedium, w - 24f);
            CanvasPrimitives.DrawCenteredText(canvas, clipped, rect.MidX, rect.MidY, fonts.BodyMedium, opt.Selected ? T3Palette.TextPrimary : T3Palette.TextSecondary);
            hitZones.RegisterRect(zoneId, action, rect, opt.Id, index: i);

            x = rect.Right + 12f;
        }
    }
}
