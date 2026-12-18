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

    public static IReadOnlyList<DoneThreadNotification> ReconcileDoneNotifications(
        IReadOnlyList<DoneThreadNotification> current,
        IReadOnlyDictionary<string, ThreadActivityStatus> previousStatuses,
        IReadOnlySet<string> dismissedThreadIds,
        IReadOnlyList<ThreadSummary> incomingThreads)
    {
        var activeById = new Dictionary<string, ThreadSummary>(StringComparer.Ordinal);
        foreach (ThreadSummary t in incomingThreads)
        {
            if (!t.IsSettled)
            {
                activeById[t.ThreadId] = t;
            }
        }

        var next = new List<DoneThreadNotification>(current.Count + 2);
        var presentIds = new HashSet<string>(StringComparer.Ordinal);

        // Keep existing notifications only if the thread is still Done and not settled
        foreach (DoneThreadNotification existing in current)
        {
            if (activeById.TryGetValue(existing.ThreadId, out ThreadSummary? thread) &&
                thread.Status == ThreadActivityStatus.Done &&
                !dismissedThreadIds.Contains(existing.ThreadId))
            {
                next.Add(existing with { ThreadTitle = thread.Title });
                presentIds.Add(existing.ThreadId);
            }
        }

        // Emit a new notification when a thread transitions into Done (not already Done on initial load)
        foreach (ThreadSummary thread in incomingThreads)
        {
            if (thread.IsSettled || thread.Status != ThreadActivityStatus.Done)
            {
                continue;
            }

            if (presentIds.Contains(thread.ThreadId) || dismissedThreadIds.Contains(thread.ThreadId))
            {
                continue;
            }

            bool transitionedToDone = previousStatuses.TryGetValue(thread.ThreadId, out ThreadActivityStatus prev) &&
                                      prev != ThreadActivityStatus.Done;
            if (transitionedToDone)
            {
                next.Insert(0, new DoneThreadNotification(
                    $"done-{thread.ThreadId}",
                    thread.ThreadId,
                    thread.ProjectName,
                    thread.ProjectMonogram,
                    thread.ProjectAccentHex,
                    thread.Title,
                    thread.LastUpdatedAt));
                presentIds.Add(thread.ThreadId);
            }
        }

        return next;
    }
}
