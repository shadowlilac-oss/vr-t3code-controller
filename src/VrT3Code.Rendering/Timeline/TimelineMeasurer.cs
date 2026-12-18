using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Timeline;

/// <summary>
/// Flattens a ThreadDetail into pre-measured timeline rows respecting TurnFoldPolicy and per-entry expand state.
/// </summary>
public static class TimelineMeasurer
{
    public const float RowGap = 10f;

    public static MeasuredTimeline Measure(
        ThreadDetail detail,
        OverlayUiState uiState,
        float contentWidth,
        DateTimeOffset now,
        T3Fonts fonts)
    {
        var rows = new List<MeasuredTimelineRow>();

        for (int t = 0; t < detail.Turns.Count; t++)
        {
            ThreadTurn turn = detail.Turns[t];
            bool isLatest = t == detail.Turns.Count - 1;
            bool workExpanded = TurnFoldPolicy.IsWorkLogExpanded(
                turn,
                isLatest,
                uiState.ExpandedTurnIds,
                uiState.CollapsedTurnIds);

            bool hasWorkLog = TurnFoldPolicy.HasCollapsibleWorkLog(turn);
            bool insertedTurnHeader = false;

            foreach (TurnEntry entry in turn.Entries)
            {
                if (entry.Kind is TurnEntryKind.UserMessage or TurnEntryKind.SteeredMessage)
                {
                    AddUserBubble(rows, entry, contentWidth, fonts);

                    if (!insertedTurnHeader && (hasWorkLog || turn.Status == TurnStatus.Running))
                    {
                        AddTurnHeader(rows, turn, workExpanded, now);
                        insertedTurnHeader = true;
                    }

                    continue;
                }

                if (!insertedTurnHeader && (hasWorkLog || turn.Status == TurnStatus.Running))
                {
                    AddTurnHeader(rows, turn, workExpanded, now);
                    insertedTurnHeader = true;
                }

                if (TurnFoldPolicy.IsIntermediateWorkEntry(entry.Kind) && !workExpanded)
                {
                    continue;
                }

                AddBodyEntry(rows, entry, uiState.ExpandedEntryIds, contentWidth, fonts);
            }
        }

        float totalHeight = 12f;
        for (int i = 0; i < rows.Count; i++)
        {
            totalHeight += rows[i].Height;
            if (i < rows.Count - 1)
            {
                totalHeight += RowGap;
            }
        }

        totalHeight += 12f;
        return new MeasuredTimeline(rows, totalHeight);
    }

    private static void AddUserBubble(List<MeasuredTimelineRow> rows, TurnEntry entry, float contentWidth, T3Fonts fonts)
    {
        float maxBubbleTextW = Math.Min(contentWidth * 0.78f, contentWidth - 80f);
        List<string> lines = TextWrapHelper.WrapLines(entry.Text ?? string.Empty, fonts.Body, maxBubbleTextW);
        float height = Math.Max(46f, (lines.Count * 30f) + 22f);
        rows.Add(new MeasuredTimelineRow(
            entry.EntryId,
            MeasuredRowKind.UserBubble,
            height,
            IsSteered: entry.Kind == TurnEntryKind.SteeredMessage,
            PlainLines: lines));
    }

    private static void AddTurnHeader(List<MeasuredTimelineRow> rows, ThreadTurn turn, bool expanded, DateTimeOffset now)
    {
        TimeSpan elapsed = (turn.CompletedAt ?? now) - turn.StartedAt;
        string duration = DurationFormatter.FormatElapsed(elapsed);
        string label = turn.Status switch
        {
            TurnStatus.Running => $"Working for {duration}",
            TurnStatus.Interrupted => $"Worked for {duration} · Interrupted",
            TurnStatus.Failed => $"Worked for {duration} · Failed",
            _ => $"Worked for {duration}",
        };

        rows.Add(new MeasuredTimelineRow(
            $"turn-hdr-{turn.TurnId}",
            MeasuredRowKind.TurnFoldHeader,
            Height: 58f,
            TargetId: turn.TurnId,
            Label: label,
            IsExpanded: expanded,
            IsRunning: turn.Status == TurnStatus.Running));
    }

    private static void AddBodyEntry(
        List<MeasuredTimelineRow> rows,
        TurnEntry entry,
        IReadOnlySet<string> expandedEntries,
        float contentWidth,
        T3Fonts fonts)
    {
        switch (entry.Kind)
        {
            case TurnEntryKind.Reasoning:
            {
                List<string> lines = TextWrapHelper.WrapLines(entry.Text ?? string.Empty, fonts.Small, contentWidth - 46f);
                float h = Math.Max(34f, (lines.Count * 26f) + 8f);
                rows.Add(new MeasuredTimelineRow(entry.EntryId, MeasuredRowKind.Reasoning, h, PlainLines: lines));
                break;
            }

            case TurnEntryKind.ToolGroup:
            {
                bool expanded = expandedEntries.Contains(entry.EntryId);
                int stepCount = entry.ToolSteps?.Count ?? 0;
                float h = 60f + (expanded ? (stepCount * 36f) + 12f : 0f);
                rows.Add(new MeasuredTimelineRow(
                    entry.EntryId,
                    MeasuredRowKind.ToolGroup,
                    h,
                    TargetId: entry.EntryId,
                    Label: entry.ToolSummaryLabel ?? "Ran tools",
                    IsExpanded: expanded,
                    IsError: entry.IsError,
                    ToolSteps: entry.ToolSteps));
                break;
            }

            case TurnEntryKind.LiveTool:
                rows.Add(new MeasuredTimelineRow(
                    entry.EntryId,
                    MeasuredRowKind.LiveTool,
                    Height: 44f,
                    Label: entry.Text ?? "Running tool...",
                    IsRunning: true));
                break;

            case TurnEntryKind.TaskList:
            {
                bool expanded = expandedEntries.Contains(entry.EntryId);
                int taskCount = entry.Tasks?.Count ?? 0;
                int doneCount = entry.Tasks?.Count(t => t.IsCompleted) ?? 0;
                string label = $"Tasks {doneCount}/{taskCount}" +
                               (string.IsNullOrWhiteSpace(entry.TaskListTitle) ? string.Empty : $" · {entry.TaskListTitle}");
                float h = 60f + (expanded ? (taskCount * 34f) + 12f : 0f);
                rows.Add(new MeasuredTimelineRow(
                    entry.EntryId,
                    MeasuredRowKind.TaskList,
                    h,
                    TargetId: entry.EntryId,
                    Label: label,
                    IsExpanded: expanded,
                    Tasks: entry.Tasks));
                break;
            }

            case TurnEntryKind.AssistantMessage:
            {
                IReadOnlyList<AssistantTextChunk> chunks = entry.Chunks is { Count: > 0 }
                    ? entry.Chunks
                    : ParagraphChunkSplitter.SplitImmediate(entry.Text ?? string.Empty, 0);

                foreach (AssistantTextChunk chunk in chunks)
                {
                    bool isFence = chunk.MarkdownText.TrimStart().StartsWith("```", StringComparison.Ordinal);
                    if (isFence)
                    {
                        string codeBody = StripCodeFence(chunk.MarkdownText);
                        List<string> codeLines = TextWrapHelper.WrapLines(codeBody, fonts.MonoSmall, contentWidth - 40f);
                        float codeH = Math.Max(48f, (codeLines.Count * 26f) + 24f);
                        rows.Add(new MeasuredTimelineRow(
                            $"{entry.EntryId}-{chunk.ChunkId}",
                            MeasuredRowKind.AssistantChunk,
                            codeH,
                            Label: "code",
                            RevealedAtMs: chunk.RevealedAtMs,
                            PlainLines: codeLines));
                    }
                    else
                    {
                        RichTextBlockLayout rich = RichTextLayout.Measure(chunk.MarkdownText, fonts, contentWidth - 10f, lineHeight: 31f);
                        rows.Add(new MeasuredTimelineRow(
                            $"{entry.EntryId}-{chunk.ChunkId}",
                            MeasuredRowKind.AssistantChunk,
                            rich.TotalHeight + 4f,
                            RevealedAtMs: chunk.RevealedAtMs,
                            RichLayout: rich));
                    }
                }

                break;
            }

            case TurnEntryKind.ApprovalOutcome:
                rows.Add(new MeasuredTimelineRow(
                    entry.EntryId,
                    MeasuredRowKind.ApprovalOutcome,
                    Height: 38f,
                    Label: entry.Text ?? "Resolved"));
                break;

            case TurnEntryKind.SystemNotice:
                rows.Add(new MeasuredTimelineRow(
                    entry.EntryId,
                    MeasuredRowKind.SystemNotice,
                    Height: 40f,
                    Label: entry.Text ?? "Notice",
                    IsError: entry.IsError));
                break;
        }
    }

    private static string StripCodeFence(string markdown)
    {
        string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int start = lines.Length > 0 && lines[0].TrimStart().StartsWith("```", StringComparison.Ordinal) ? 1 : 0;
        int end = lines.Length > start && lines[^1].TrimStart().StartsWith("```", StringComparison.Ordinal)
            ? lines.Length - 1
            : lines.Length;
        return string.Join('\n', lines[start..end]);
    }
}
