using SkiaSharp;

namespace VrT3Code.Rendering.Layout;

public enum HitActionKind
{
    None = 0,
    ToggleNewThread = 1,
    SelectThread = 2,
    ToggleLimitsMode = 3,
    CloseDrawer = 4,
    PeekBehindOverride = 5,
    ReturnToPendingOverride = 6,
    CyclePendingOverride = 7,
    ApproveOnce = 8,
    ApproveForSession = 9,
    DeclineApproval = 10,
    SelectQuestionStep = 11,
    ToggleQuestionOption = 12,
    SubmitQuestionAnswers = 13,
    ToggleVoiceRecord = 14,
    CancelVoiceRecord = 15,
    StopActiveRun = 16,
    ToggleTurnFold = 17,
    ToggleEntryExpand = 18,
    JumpToFeedBottom = 19,
    SelectNewThreadEnv = 20,
    SelectNewThreadProject = 21,
    SelectNewThreadProvider = 22,
    ClearNewThreadPrompt = 23,
    LaunchNewThread = 24,
    SettleThread = 25,
    DismissNotification = 26,
    SettleDoneNotification = 27,
    FocusPendingNotification = 28,
}

public sealed record HitZone(
    string ZoneId,
    HitActionKind Action,
    SKRect Bounds,
    string? TargetId = null,
    int Index = 0,
    bool IsCircle = false)
{
    public bool Contains(float x, float y)
    {
        if (!IsCircle)
        {
            return Bounds.Contains(x, y);
        }

        float dx = x - Bounds.MidX;
        float dy = y - Bounds.MidY;
        float r = Math.Min(Bounds.Width, Bounds.Height) * 0.5f;
        return (dx * dx) + (dy * dy) <= (r * r);
    }
}
