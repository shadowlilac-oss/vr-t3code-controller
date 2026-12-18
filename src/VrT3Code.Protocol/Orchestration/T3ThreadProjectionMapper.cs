using System.Text.Json;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;

namespace VrT3Code.Protocol.Orchestration;

/// <summary>
/// Maps T3 Code bounded/live thread projection JSON into authentic interleaved ThreadTurn entries
/// with paragraph-chunked assistant output and grouped completed tool steps.
/// </summary>
public sealed class T3ThreadProjectionMapper
{
    private readonly Dictionary<string, ParagraphChunkSplitter> _splittersByEntryId = new(StringComparer.Ordinal);

    public ThreadDetail MapThreadProjection(string threadId, JsonElement root, long nowMs)
    {
        JsonElement data = root.ValueKind == JsonValueKind.Object &&
                           T3JsonParsers.TryGetObject(root, out JsonElement inner, "projection", "thread", "snapshot", "data")
            ? inner
            : root;

        var turns = new List<ThreadTurn>();
        bool isStreaming = false;

        if (T3JsonParsers.TryGetArray(data, out JsonElement runsArr, "runs", "turns"))
        {
            int idx = 0;
            foreach (JsonElement runEl in runsArr.EnumerateArray())
            {
                ThreadTurn mapped = MapSingleTurn(runEl, idx, nowMs);
                if (mapped.Status == TurnStatus.Running)
                {
                    isStreaming = true;
                }

                turns.Add(mapped);
                idx++;
            }
        }
        else if (T3JsonParsers.TryGetArray(data, out JsonElement flatItems, "items", "entries"))
        {
            ThreadTurn synthetic = MapItemsIntoTurn("turn-0", 0, TurnStatus.Completed, DateTimeOffset.UtcNow, null, flatItems, nowMs);
            turns.Add(synthetic);
        }

        return new ThreadDetail(threadId, turns, isStreaming, DateTimeOffset.UtcNow);
    }

    public void TickActiveSplitters(long nowMs)
    {
        foreach (ParagraphChunkSplitter splitter in _splittersByEntryId.Values)
        {
            splitter.Tick(nowMs);
        }
    }

    private ThreadTurn MapSingleTurn(JsonElement runEl, int turnIndex, long nowMs)
    {
        string turnId = T3JsonParsers.ReadString(runEl, "runId", "turnId", "id") ?? $"turn-{turnIndex}";
        TurnStatus status = ParseTurnStatus(T3JsonParsers.ReadString(runEl, "status", "state"));
        DateTimeOffset startedAt = T3JsonParsers.ReadTimestamp(runEl, "startedAt", "createdAt") ?? DateTimeOffset.UtcNow;
        DateTimeOffset? completedAt = T3JsonParsers.ReadTimestamp(runEl, "completedAt", "finishedAt", "endedAt");

        if (T3JsonParsers.TryGetArray(runEl, out JsonElement itemsArr, "items", "entries", "events"))
        {
            return MapItemsIntoTurn(turnId, turnIndex, status, startedAt, completedAt, itemsArr, nowMs);
        }

        return new ThreadTurn(turnId, turnIndex, status, startedAt, completedAt, null, Array.Empty<TurnEntry>());
    }

    private ThreadTurn MapItemsIntoTurn(
        string turnId,
        int turnIndex,
        TurnStatus status,
        DateTimeOffset startedAt,
        DateTimeOffset? completedAt,
        JsonElement itemsArr,
        long nowMs)
    {
        var entries = new List<TurnEntry>();
        var pendingToolGroup = new List<ToolStepItem>();
        int groupIndex = 0;

        foreach (JsonElement itemEl in itemsArr.EnumerateArray())
        {
            string entryId = T3JsonParsers.ReadString(itemEl, "itemId", "id") ?? $"{turnId}-item-{entries.Count}";
            string rawType = (T3JsonParsers.ReadString(itemEl, "type", "kind") ?? string.Empty).ToLowerInvariant();
            DateTimeOffset ts = T3JsonParsers.ReadTimestamp(itemEl, "timestamp", "createdAt", "updatedAt") ?? startedAt;

            if (TryMapToolStep(itemEl, entryId, rawType, ts, out ToolStepItem? toolStep))
            {
                if (toolStep!.Status == ToolStepStatus.Running)
                {
                    FlushToolGroupIfNeeded(entries, pendingToolGroup, turnId, ref groupIndex, ts);
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.LiveTool,
                        ts,
                        Text: toolStep.Label,
                        ToolSteps: new[] { toolStep }));
                }
                else
                {
                    pendingToolGroup.Add(toolStep);
                }

                continue;
            }

            FlushToolGroupIfNeeded(entries, pendingToolGroup, turnId, ref groupIndex, ts);

            switch (rawType)
            {
                case "user_message":
                    bool isSteered = T3JsonParsers.ReadBool(itemEl, "isSteered", "steered") ?? false;
                    entries.Add(new TurnEntry(
                        entryId,
                        isSteered ? TurnEntryKind.SteeredMessage : TurnEntryKind.UserMessage,
                        ts,
                        Text: ExtractText(itemEl)));
                    break;

                case "reasoning":
                    string reasoning = ExtractText(itemEl);
                    if (!string.IsNullOrWhiteSpace(reasoning))
                    {
                        entries.Add(new TurnEntry(entryId, TurnEntryKind.Reasoning, ts, Text: reasoning));
                    }

                    break;

                case "todo_list":
                    entries.Add(MapTaskList(itemEl, entryId, ts));
                    break;

                case "assistant_message":
                case "proposed_plan":
                    string markdown = ExtractText(itemEl);
                    bool itemCompleted = status != TurnStatus.Running ||
                                         (T3JsonParsers.ReadBool(itemEl, "completed", "isComplete") ?? false);
                    var chunks = UpdateParagraphChunks(entryId, markdown, nowMs, itemCompleted);
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.AssistantMessage,
                        ts,
                        Text: markdown,
                        Chunks: chunks));
                    break;

                case "run_interrupt_result":
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.SystemNotice,
                        ts,
                        Text: T3JsonParsers.ReadString(itemEl, "message", "text") ?? "Run interrupted"));
                    break;

                case "error":
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.SystemNotice,
                        ts,
                        Text: T3JsonParsers.ReadString(itemEl, "message", "error", "text") ?? "Run failed",
                        IsError: true));
                    break;

                case "system_notice":
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.SystemNotice,
                        ts,
                        Text: ExtractText(itemEl)));
                    break;

                case "approval_request":
                    string decision = T3JsonParsers.ReadString(itemEl, "decision", "outcome") ?? "Pending approval";
                    string title = T3JsonParsers.ReadString(itemEl, "title", "command") ?? "Action";
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.ApprovalOutcome,
                        ts,
                        Text: $"{decision}: {title}"));
                    break;
            }
        }

        FlushToolGroupIfNeeded(entries, pendingToolGroup, turnId, ref groupIndex, completedAt ?? startedAt);

        return new ThreadTurn(
            turnId,
            turnIndex,
            status,
            startedAt,
            completedAt,
            null,
            entries);
    }

    private AssistantTextChunk[] UpdateParagraphChunks(
        string entryId,
        string markdown,
        long nowMs,
        bool isCompleted)
    {
        if (!_splittersByEntryId.TryGetValue(entryId, out ParagraphChunkSplitter? splitter))
        {
            splitter = new ParagraphChunkSplitter();
            _splittersByEntryId[entryId] = splitter;
        }

        splitter.SetFullText(markdown, nowMs, isCompleted);
        return splitter.RevealedChunks.ToArray();
    }

    private static void FlushToolGroupIfNeeded(
        List<TurnEntry> entries,
        List<ToolStepItem> group,
        string turnId,
        ref int groupIndex,
        DateTimeOffset ts)
    {
        if (group.Count == 0)
        {
            return;
        }

        ToolStepItem[] steps = group.ToArray();
        group.Clear();
        groupIndex++;

        entries.Add(new TurnEntry(
            $"{turnId}-tg-{groupIndex}",
            TurnEntryKind.ToolGroup,
            ts,
            ToolSteps: steps,
            ToolSummaryLabel: ToolGroupAccumulator.BuildSummaryLabel(steps),
            IsError: ToolGroupAccumulator.HasAnyError(steps)));
    }

    private static bool TryMapToolStep(
        JsonElement itemEl,
        string entryId,
        string rawType,
        DateTimeOffset ts,
        out ToolStepItem? step)
    {
        ToolStepKind? kind = rawType switch
        {
            "file_change" => ToolStepKind.Edit,
            "command_execution" => ToolStepKind.Command,
            "file_search" => ToolStepKind.Search,
            "web_search" => ToolStepKind.Search,
            "file_read" => ToolStepKind.Read,
            "tool_call" => InferToolKindFromName(T3JsonParsers.ReadString(itemEl, "toolName", "name")),
            _ => null,
        };

        if (!kind.HasValue)
        {
            step = null;
            return false;
        }

        string rawStatus = (T3JsonParsers.ReadString(itemEl, "status", "state") ?? "completed").ToLowerInvariant();
        ToolStepStatus stepStatus = rawStatus switch
        {
            "running" or "in_progress" or "pending" => ToolStepStatus.Running,
            "error" or "failed" => ToolStepStatus.Error,
            _ => ToolStepStatus.Done,
        };

        string label = T3JsonParsers.ReadString(itemEl, "command", "filePath", "path", "query", "title", "toolName")
            ?? rawType;
        string? detail = T3JsonParsers.ReadString(itemEl, "output", "summary", "error", "detail");
        DateTimeOffset? doneAt = T3JsonParsers.ReadTimestamp(itemEl, "completedAt", "endedAt");

        step = new ToolStepItem(entryId, kind.Value, stepStatus, label, detail, ts, doneAt);
        return true;
    }

    private static ToolStepKind InferToolKindFromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return ToolStepKind.Other;
        }

        string lower = name.ToLowerInvariant();
        if (lower.Contains("read", StringComparison.Ordinal) || lower.Contains("view", StringComparison.Ordinal))
        {
            return ToolStepKind.Read;
        }

        if (lower.Contains("edit", StringComparison.Ordinal) || lower.Contains("write", StringComparison.Ordinal) || lower.Contains("patch", StringComparison.Ordinal))
        {
            return ToolStepKind.Edit;
        }

        if (lower.Contains("bash", StringComparison.Ordinal) || lower.Contains("shell", StringComparison.Ordinal) || lower.Contains("cmd", StringComparison.Ordinal) || lower.Contains("exec", StringComparison.Ordinal))
        {
            return ToolStepKind.Command;
        }

        if (lower.Contains("search", StringComparison.Ordinal) || lower.Contains("grep", StringComparison.Ordinal) || lower.Contains("find", StringComparison.Ordinal))
        {
            return ToolStepKind.Search;
        }

        return ToolStepKind.Other;
    }

    private static TurnEntry MapTaskList(JsonElement itemEl, string entryId, DateTimeOffset ts)
    {
        var tasks = new List<TaskChecklistItem>();
        if (T3JsonParsers.TryGetArray(itemEl, out JsonElement arr, "items", "tasks", "todos"))
        {
            int idx = 0;
            foreach (JsonElement tEl in arr.EnumerateArray())
            {
                string id = T3JsonParsers.ReadString(tEl, "id") ?? $"{entryId}-t{idx}";
                string title = T3JsonParsers.ReadString(tEl, "title", "content", "text") ?? $"Task {idx + 1}";
                string st = (T3JsonParsers.ReadString(tEl, "status", "state") ?? string.Empty).ToLowerInvariant();
                bool done = st is "done" or "completed" || (T3JsonParsers.ReadBool(tEl, "completed", "done") ?? false);
                bool inProgress = !done && st is "in_progress" or "running" or "active";
                tasks.Add(new TaskChecklistItem(id, title, done, inProgress));
                idx++;
            }
        }

        string listTitle = T3JsonParsers.ReadString(itemEl, "title", "label") ?? "Tasks";
        return new TurnEntry(entryId, TurnEntryKind.TaskList, ts, Tasks: tasks, TaskListTitle: listTitle);
    }

    private static string ExtractText(JsonElement el)
    {
        return T3JsonParsers.ReadString(el, "text", "markdown", "content", "message", "summary") ?? string.Empty;
    }

    private static TurnStatus ParseTurnStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return TurnStatus.Completed;
        }

        string lower = raw.ToLowerInvariant();
        if (lower.Contains("running", StringComparison.Ordinal) || lower.Contains("active", StringComparison.Ordinal) || lower.Contains("working", StringComparison.Ordinal))
        {
            return TurnStatus.Running;
        }

        if (lower.Contains("interrupt", StringComparison.Ordinal) || lower.Contains("stop", StringComparison.Ordinal) || lower.Contains("cancel", StringComparison.Ordinal))
        {
            return TurnStatus.Interrupted;
        }

        if (lower.Contains("fail", StringComparison.Ordinal) || lower.Contains("error", StringComparison.Ordinal))
        {
            return TurnStatus.Failed;
        }

        return TurnStatus.Completed;
    }
}
