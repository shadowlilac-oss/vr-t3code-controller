using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Drawer;

/// <summary>
/// Renders the Bottom Hinged Drawer surface (1536x620) across PendingOverride, NewThread, and Thread modes.
/// </summary>
public sealed class DrawerRenderer
{
    public float Render(
        SKCanvas canvas,
        BackendSnapshot snapshot,
        OverlayUiState uiState,
        float feedScrollPx,
        bool showJumpToBottom,
        string? hoveredZoneId,
        DateTimeOffset now,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones,
        PointerCursorState? pointerCursor = null)
    {
        hitZones.Clear();
        canvas.Clear(SKColors.Transparent);

        DrawerMode mode = uiState.ResolveDrawerMode(snapshot.PendingInputs.Count);
        if (mode == DrawerMode.Closed)
        {
            return 0f;
        }

        SKColor outerBorder = T3Palette.BorderSubtle;
        if (mode == DrawerMode.PendingOverride && snapshot.PendingInputs.Count > 0)
        {
            int idx = Math.Clamp(uiState.ActiveOverrideIndex, 0, snapshot.PendingInputs.Count - 1);
            outerBorder = snapshot.PendingInputs[idx].Kind == PendingRequestKind.Approval
                ? T3Palette.WithAlpha(T3Palette.StatusApproval, 175)
                : T3Palette.WithAlpha(T3Palette.StatusInput, 175);
        }

        SKRect outer = new(1f, 1f, PanelMetrics.DrawerWidth - 1f, PanelMetrics.DrawerHeight - 1f);
        CanvasPrimitives.DrawRoundedSurface(canvas, outer, PanelMetrics.OuterRadius, T3Palette.PanelBackground, outerBorder, 1.8f);

        float resultHeight;
        switch (mode)
        {
            case DrawerMode.PendingOverride when snapshot.PendingInputs.Count > 0:
            {
                int idx = Math.Clamp(uiState.ActiveOverrideIndex, 0, snapshot.PendingInputs.Count - 1);
                PendingInputItem item = snapshot.PendingInputs[idx];
                if (item.Kind == PendingRequestKind.Approval)
                {
                    ApprovalOverrideRenderer.Draw(canvas, item, idx, snapshot.PendingInputs.Count, hoveredZoneId, fonts, hitZones);
                }
                else
                {
                    QuestionOverrideRenderer.Draw(
                        canvas,
                        item,
                        idx,
                        snapshot.PendingInputs.Count,
                        uiState.ActiveQuestionDraft,
                        uiState.VoiceSession,
                        snapshot.VoiceStatus.Available,
                        hoveredZoneId,
                        fonts,
                        hitZones);
                }

                resultHeight = PanelMetrics.DrawerHeight;
                break;
            }

            case DrawerMode.NewThread:
                NewThreadDrawerRenderer.Draw(canvas, snapshot, uiState, hoveredZoneId, fonts, hitZones);
                resultHeight = PanelMetrics.DrawerHeight;
                break;

            default:
                resultHeight = ThreadDrawerRenderer.Draw(
                    canvas,
                    snapshot,
                    uiState,
                    feedScrollPx,
                    showJumpToBottom,
                    hoveredZoneId,
                    now,
                    nowMs,
                    fonts,
                    hitZones);
                break;
        }

        if (pointerCursor.HasValue)
        {
            PointerCursorRenderer.Draw(canvas, pointerCursor.Value);
        }

        return resultHeight;
    }
}
