using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.State;

/// <summary>
/// Orders active wrist cards by priority:
/// 1) NeedsApproval / NeedsInput always at the very start
/// 2) Working / Stopped / Idle normal threads next
/// 3) Done threads automatically moved to the back
/// Settled threads are removed from the wrist bar.
/// </summary>
public static class ThreadOrderingPolicy
{
    public static int GetPriorityTier(ThreadActivityStatus status) => status switch
    {
        ThreadActivityStatus.NeedsApproval => 0,
        ThreadActivityStatus.NeedsInput => 0,
        ThreadActivityStatus.Working => 1,
        ThreadActivityStatus.Stopped => 1,
        ThreadActivityStatus.Idle => 1,
        ThreadActivityStatus.Done => 2,
        _ => 1,
    };

    public static IReadOnlyList<ThreadSummary> OrderForWristBar(IReadOnlyList<ThreadSummary> threads)
    {
        if (threads.Count == 0)
        {
            return Array.Empty<ThreadSummary>();
        }

        var indexed = new List<(ThreadSummary Thread, int OriginalIndex)>(threads.Count);
        for (int i = 0; i < threads.Count; i++)
        {
            if (!threads[i].IsSettled)
            {
                indexed.Add((threads[i], i));
            }
        }

        indexed.Sort(static (a, b) =>
        {
            int tierA = GetPriorityTier(a.Thread.Status);
            int tierB = GetPriorityTier(b.Thread.Status);
            int tierCmp = tierA.CompareTo(tierB);
            if (tierCmp != 0)
            {
                return tierCmp;
            }

            // Within the NeedsInput tier, prioritize approvals slightly ahead of questions, then older/more urgent
            if (tierA == 0)
            {
                int kindA = a.Thread.Status == ThreadActivityStatus.NeedsApproval ? 0 : 1;
                int kindB = b.Thread.Status == ThreadActivityStatus.NeedsApproval ? 0 : 1;
                int kindCmp = kindA.CompareTo(kindB);
                if (kindCmp != 0)
                {
                    return kindCmp;
                }
            }

            // Preserve stable recency order within each tier
            int timeCmp = b.Thread.LastUpdatedAt.CompareTo(a.Thread.LastUpdatedAt);
            return timeCmp != 0 ? timeCmp : a.OriginalIndex.CompareTo(b.OriginalIndex);
        });

        ThreadSummary[] ordered = new ThreadSummary[indexed.Count];
        for (int i = 0; i < indexed.Count; i++)
        {
            ordered[i] = indexed[i].Thread;
        }

        return ordered;
    }

    public static string DoneNotificationId(string threadId) => $"done-{threadId}";

    public static string PendingNotificationId(string requestId) => $"req-{requestId}";

    public static IReadOnlyList<WristNotification> ReconcileNotifications(
        IReadOnlyList<WristNotification> current,
        IReadOnlyDictionary<string, ThreadActivityStatus> previousStatuses,
        IReadOnlySet<string> dismissedNotificationIds,
        IReadOnlyList<ThreadSummary> incomingThreads,
        IReadOnlyList<PendingInputItem> pendingInputs)
    {
        var activeById = new Dictionary<string, ThreadSummary>(StringComparer.Ordinal);
        foreach (ThreadSummary t in incomingThreads)
        {
            if (!t.IsSettled)
            {
                activeById[t.ThreadId] = t;
            }
        }

        var next = new List<WristNotification>(pendingInputs.Count + current.Count + 2);
        var presentIds = new HashSet<string>(StringComparer.Ordinal);

        // 1. Live pending approvals and agent questions (unless dismissed by the user)
        foreach (PendingInputItem pending in pendingInputs)
        {
            string notifId = PendingNotificationId(pending.RequestId);
            if (dismissedNotificationIds.Contains(notifId) || presentIds.Contains(notifId))
            {
                continue;
            }

            WristNotificationKind kind = pending.Kind == PendingRequestKind.Approval
                ? WristNotificationKind.ApprovalNeeded
                : WristNotificationKind.QuestionNeeded;

            string? detail = pending.Kind == PendingRequestKind.Approval
                ? pending.ApprovalTitle ?? "Approval requested"
                : BuildQuestionDetail(pending);

            next.Add(new WristNotification(
                notifId,
                kind,
                pending.ThreadId,
                pending.ProjectName,
                pending.ProjectMonogram,
                pending.ProjectAccentHex,
                pending.ThreadTitle,
                detail,
                pending.RequestId,
                pending.CreatedAt));
            presentIds.Add(notifId);
        }

        // 2. Keep existing ThreadDone notifications while thread remains Done and unsettled
        foreach (WristNotification existing in current)
        {
            if (existing.Kind != WristNotificationKind.ThreadDone)
            {
                continue;
            }

            if (activeById.TryGetValue(existing.ThreadId, out ThreadSummary? thread) &&
                thread.Status == ThreadActivityStatus.Done &&
                !dismissedNotificationIds.Contains(existing.NotificationId) &&
                !presentIds.Contains(existing.NotificationId))
            {
                next.Add(existing with { ThreadTitle = thread.Title });
                presentIds.Add(existing.NotificationId);
            }
        }

        // 3. Emit a new ThreadDone notification when a thread transitions into Done
        foreach (ThreadSummary thread in incomingThreads)
        {
            if (thread.IsSettled || thread.Status != ThreadActivityStatus.Done)
            {
                continue;
            }

            string notifId = DoneNotificationId(thread.ThreadId);
            if (presentIds.Contains(notifId) || dismissedNotificationIds.Contains(notifId))
            {
                continue;
            }

            bool transitionedToDone = previousStatuses.TryGetValue(thread.ThreadId, out ThreadActivityStatus prev) &&
                                      prev != ThreadActivityStatus.Done;
            if (transitionedToDone)
            {
                next.Add(new WristNotification(
                    notifId,
                    WristNotificationKind.ThreadDone,
                    thread.ThreadId,
                    thread.ProjectName,
                    thread.ProjectMonogram,
                    thread.ProjectAccentHex,
                    thread.Title,
                    null,
                    null,
                    thread.LastUpdatedAt));
                presentIds.Add(notifId);
            }
        }

        // Priority sort: Approvals -> Questions -> Done, newest first within each kind
        next.Sort(static (a, b) =>
        {
            int kindCmp = ((int)a.Kind).CompareTo((int)b.Kind);
            return kindCmp != 0 ? kindCmp : b.CreatedAt.CompareTo(a.CreatedAt);
        });

        return next;
    }

    private static string BuildQuestionDetail(PendingInputItem pending)
    {
        if (pending.Questions is null || pending.Questions.Count == 0)
        {
            return "Input requested";
        }

        string firstHeader = pending.Questions[0].Header;
        return pending.Questions.Count > 1
            ? $"{firstHeader} ({pending.Questions.Count} questions)"
            : firstHeader;
    }
}
