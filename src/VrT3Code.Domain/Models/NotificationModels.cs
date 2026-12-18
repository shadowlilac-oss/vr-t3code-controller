namespace VrT3Code.Domain.Models;

public enum WristNotificationKind
{
    ApprovalNeeded = 0,
    QuestionNeeded = 1,
    ThreadDone = 2,
}

/// <summary>
/// Notification item displayed in the floating stack above the wrist base bar.
/// Supports approvals, agent questions, and finished threads.
/// Dismissing (X) strictly hides the notification without settling or declining anything.
/// </summary>
public sealed record WristNotification(
    string NotificationId,
    WristNotificationKind Kind,
    string ThreadId,
    string ProjectName,
    string ProjectMonogram,
    string ProjectAccentHex,
    string ThreadTitle,
    string? DetailText,
    string? RequestId,
    DateTimeOffset CreatedAt);
