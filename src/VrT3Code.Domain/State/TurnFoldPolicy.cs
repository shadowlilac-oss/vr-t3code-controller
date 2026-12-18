using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.State;

/// <summary>
/// Mirrors T3 Code's turn folding behavior: settled turns auto-collapse their work log
/// into "Worked for Xm Ys ▸" unless explicitly expanded, while running turns stay expanded.
/// </summary>
public static class TurnFoldPolicy
{
    public static bool IsWorkLogExpanded(
        ThreadTurn turn,
        bool isLatestTurn,
        IReadOnlySet<string> explicitlyExpandedTurnIds,
        IReadOnlySet<string> explicitlyCollapsedTurnIds)
    {
        if (turn.Status == TurnStatus.Running)
        {
            return !explicitlyCollapsedTurnIds.Contains(turn.TurnId);
        }

        if (explicitlyExpandedTurnIds.Contains(turn.TurnId))
        {
            return true;
        }

        if (explicitlyCollapsedTurnIds.Contains(turn.TurnId))
        {
            return false;
        }

        // Settled turns auto-fold their intermediate work log (reasoning, tools, tasks),
        // keeping only the user prompt, the "Worked for Xm Ys ▸" pill, and the final assistant response visible.
        return false && isLatestTurn;
    }

    public static bool IsIntermediateWorkEntry(TurnEntryKind kind) => kind switch
    {
        TurnEntryKind.Reasoning => true,
        TurnEntryKind.ToolGroup => true,
        TurnEntryKind.LiveTool => true,
        TurnEntryKind.TaskList => true,
        TurnEntryKind.ApprovalOutcome => true,
        _ => false,
    };

    public static bool HasCollapsibleWorkLog(ThreadTurn turn)
    {
        foreach (TurnEntry entry in turn.Entries)
        {
            if (IsIntermediateWorkEntry(entry.Kind))
            {
                return true;
            }
        }

        return false;
    }
}
