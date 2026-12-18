namespace VrT3Code.Domain.Models;

/// <summary>
/// Compact notification banner displayed above the wrist bar when a thread finishes.
/// Closing hides the notification without settling the thread; tapping Settle settles the thread.
/// </summary>
public sealed record DoneThreadNotification(
    string NotificationId,
    string ThreadId,
    string ProjectName,
    string ProjectMonogram,
    string ProjectAccentHex,
    string ThreadTitle,
    DateTimeOffset CompletedAt);
