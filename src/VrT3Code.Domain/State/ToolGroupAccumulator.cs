using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.State;

/// <summary>
/// Produces T3 Code's compact tool-group summary phrasing (e.g. "Read 4 files, changed 2 files, and ran 3 commands").
/// </summary>
public static class ToolGroupAccumulator
{
    public static string BuildSummaryLabel(IReadOnlyList<ToolStepItem> steps)
    {
        if (steps.Count == 0)
        {
            return "Ran 0 tools";
        }

        int reads = 0;
        int edits = 0;
        int commands = 0;
        int searches = 0;
        int others = 0;

        foreach (ToolStepItem step in steps)
        {
            switch (step.Kind)
            {
                case ToolStepKind.Read:
                    reads++;
                    break;
                case ToolStepKind.Edit:
                    edits++;
                    break;
                case ToolStepKind.Command:
                    commands++;
                    break;
                case ToolStepKind.Search:
                    searches++;
                    break;
                default:
                    others++;
                    break;
            }
        }

        var parts = new List<string>(5);
        if (reads > 0)
        {
            parts.Add($"read {reads} {(reads == 1 ? "file" : "files")}");
        }

        if (searches > 0)
        {
            parts.Add($"searched {searches} {(searches == 1 ? "time" : "times")}");
        }

        if (edits > 0)
        {
            parts.Add($"changed {edits} {(edits == 1 ? "file" : "files")}");
        }

        if (commands > 0)
        {
            parts.Add($"ran {commands} {(commands == 1 ? "command" : "commands")}");
        }

        if (others > 0)
        {
            parts.Add($"ran {others} {(others == 1 ? "tool" : "tools")}");
        }

        string joined = JoinNatural(parts);
        return char.ToUpperInvariant(joined[0]) + joined[1..];
    }

    public static bool HasAnyError(IReadOnlyList<ToolStepItem> steps)
    {
        foreach (ToolStepItem step in steps)
        {
            if (step.Status == ToolStepStatus.Error)
            {
                return true;
            }
        }

        return false;
    }

    private static string JoinNatural(IReadOnlyList<string> parts)
    {
        return parts.Count switch
        {
            0 => "ran 0 tools",
            1 => parts[0],
            2 => $"{parts[0]} and {parts[1]}",
            _ => string.Join(", ", parts.Take(parts.Count - 1)) + ", and " + parts[^1],
        };
    }
}
