using System.Text.Json;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;

namespace VrT3Code.Protocol.Orchestration;

/// <summary>
/// Maps T3 Code v2 bounded/live thread projection JSON (OrchestrationV2ThreadProjection)
/// into interleaved ThreadTurn entries with paragraph-chunked assistant output and grouped tool steps.
/// </summary>
public sealed class T3ThreadProjectionMapper
{
    private readonly Dictionary<string, ParagraphChunkSplitter> _splittersByEntryId = new(StringComparer.Ordinal);

    public ThreadDetail MapThreadProjection(string threadId, JsonElement root, long nowMs)
    {
        JsonElement data = UnwrapProjectionRoot(root);
        Dictionary<string, string> messageTextById = BuildMessageTextLookup(data);
        var turns = new List<ThreadTurn>();
        bool isStreaming = false;

        // Real T3 Code v2 projection places flattened items in visibleTurnItems[] / turnItems[] alongside runs[].
        if (T3JsonParsers.TryGetArray(data, out JsonElement visibleArr, "visibleTurnItems", "turnItems") &&
            visibleArr.GetArrayLength() > 0)
        {
            MapProjectedTurnItemsIntoTurns(data, visibleArr, messageTextById, turns, ref isStreaming, nowMs);
        }
        else if (T3JsonParsers.TryGetArray(data, out JsonElement runsArr, "runs", "turns") &&
                 runsArr.GetArrayLength() > 0)
        {
            int idx = 0;
            foreach (JsonElement runEl in runsArr.EnumerateArray())
            {
                ThreadTurn mapped = MapNestedRun(runEl, idx, messageTextById, nowMs);
                if (mapped.Status == TurnStatus.Running)
                {
                    isStreaming = true;
                }

                if (mapped.Entries.Count > 0 || runsArr.GetArrayLength() == 1)
                {
                    turns.Add(mapped);
                    idx++;
                }
            }
        }
        else if (T3JsonParsers.TryGetArray(data, out JsonElement flatItems, "items", "entries"))
        {
            ThreadTurn synthetic = MapItemsIntoTurn(
                "turn-0",
                0,
                TurnStatus.Completed,
                DateTimeOffset.UtcNow,
                null,
                flatItems.EnumerateArray(),
                messageTextById,
                nowMs);
            turns.Add(synthetic);
        }

        // Fallback if a thread has messages[] without turnItems[]
        if (turns.Count == 0 && T3JsonParsers.TryGetArray(data, out JsonElement msgsArr, "messages") && msgsArr.GetArrayLength() > 0)
        {
            MapMessagesFallback(msgsArr, turns, ref isStreaming, nowMs);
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

    private static JsonElement UnwrapProjectionRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return root;
        }

        JsonElement current = root;
        for (int depth = 0; depth < 3; depth++)
        {
            if (T3JsonParsers.TryGetArray(current, out _, "visibleTurnItems", "turnItems", "runs", "turns", "messages", "items"))
            {
                break;
            }

            if (T3JsonParsers.TryGetObject(current, out JsonElement inner, "projection", "snapshot", "thread", "data"))
            {
                current = inner;
                continue;
            }

            break;
        }

        return current;
    }

    private static Dictionary<string, string> BuildMessageTextLookup(JsonElement data)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!T3JsonParsers.TryGetArray(data, out JsonElement msgsArr, "messages"))
        {
            return map;
        }

        foreach (JsonElement msg in msgsArr.EnumerateArray())
        {
            string? id = T3JsonParsers.ReadString(msg, "id", "messageId");
            string? text = T3JsonParsers.ReadString(msg, "text", "markdown", "content");
            if (!string.IsNullOrWhiteSpace(id) && text is not null)
            {
                map[id] = text;
            }
        }

        return map;
    }

    private void MapProjectedTurnItemsIntoTurns(
        JsonElement data,
        JsonElement projectedArr,
        Dictionary<string, string> messageTextById,
        List<ThreadTurn> turns,
        ref bool isStreaming,
        long nowMs)
    {
        var runMeta = new Dictionary<string, (TurnStatus Status, DateTimeOffset StartedAt, DateTimeOffset? CompletedAt)>(StringComparer.Ordinal);
        if (T3JsonParsers.TryGetArray(data, out JsonElement runsArr, "runs"))
        {
            foreach (JsonElement runEl in runsArr.EnumerateArray())
            {
                string? rid = T3JsonParsers.ReadString(runEl, "id", "runId");
                if (string.IsNullOrWhiteSpace(rid))
                {
                    continue;
                }

                TurnStatus status = ParseTurnStatus(T3JsonParsers.ReadString(runEl, "status", "state"));
                DateTimeOffset started = T3JsonParsers.ReadTimestamp(runEl, "startedAt", "requestedAt", "createdAt")
                    ?? DateTimeOffset.UtcNow;
                DateTimeOffset? completed = T3JsonParsers.ReadTimestamp(runEl, "completedAt", "finishedAt", "endedAt");
                runMeta[rid] = (status, started, completed);
            }
        }

        var buckets = new List<(string RunKey, List<JsonElement> Items)>();
        var bucketIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        int syntheticTurnCounter = 0;
        string? currentSyntheticKey = null;

        foreach (JsonElement row in projectedArr.EnumerateArray())
        {
            JsonElement item = row.ValueKind == JsonValueKind.Object &&
                               T3JsonParsers.TryGetObject(row, out JsonElement unwrapped, "item")
                ? unwrapped
                : row;

            string? explicitRunId = T3JsonParsers.ReadString(item, "runId", "turnId");
            string rawType = (T3JsonParsers.ReadString(item, "type", "kind") ?? string.Empty).ToLowerInvariant();
            string runKey;
            if (!string.IsNullOrWhiteSpace(explicitRunId))
            {
                runKey = explicitRunId;
            }
            else
            {
                bool startsTurn = rawType == "user_message" &&
                                  !string.Equals(T3JsonParsers.ReadString(item, "inputIntent"), "steer", StringComparison.OrdinalIgnoreCase);
                if (currentSyntheticKey is null || startsTurn)
                {
                    syntheticTurnCounter++;
                    currentSyntheticKey = $"turn-{syntheticTurnCounter}";
                }

                runKey = currentSyntheticKey;
            }

            if (!bucketIndex.TryGetValue(runKey, out int idx))
            {
                idx = buckets.Count;
                bucketIndex[runKey] = idx;
                buckets.Add((runKey, new List<JsonElement>()));
            }

            buckets[idx].Items.Add(item);
        }

        for (int i = 0; i < buckets.Count; i++)
        {
            (string runKey, List<JsonElement> items) = buckets[i];
            TurnStatus status = TurnStatus.Completed;
            DateTimeOffset startedAt = DateTimeOffset.UtcNow;
            DateTimeOffset? completedAt = null;

            if (runMeta.TryGetValue(runKey, out var meta))
            {
                status = meta.Status;
                startedAt = meta.StartedAt;
                completedAt = meta.CompletedAt;
            }

            ThreadTurn turn = MapItemsIntoTurn(runKey, i, status, startedAt, completedAt, items, messageTextById, nowMs);
            if (turn.Status == TurnStatus.Running || items.Any(it => T3JsonParsers.ReadBool(it, "streaming") == true))
            {
                isStreaming = true;
            }

            if (turn.Entries.Count > 0)
            {
                turns.Add(turn);
            }
        }
    }

    private void MapMessagesFallback(
        JsonElement msgsArr,
        List<ThreadTurn> turns,
        ref bool isStreaming,
        long nowMs)
    {
        var entries = new List<TurnEntry>();
        foreach (JsonElement msg in msgsArr.EnumerateArray())
        {
            string id = T3JsonParsers.ReadString(msg, "id") ?? $"msg-{entries.Count}";
            string role = (T3JsonParsers.ReadString(msg, "role") ?? string.Empty).ToLowerInvariant();
            string text = T3JsonParsers.ReadString(msg, "text", "content") ?? string.Empty;
            DateTimeOffset ts = T3JsonParsers.ReadTimestamp(msg, "createdAt", "updatedAt") ?? DateTimeOffset.UtcNow;
            bool streaming = T3JsonParsers.ReadBool(msg, "streaming") ?? false;
            if (streaming)
            {
                isStreaming = true;
            }

            if (role == "user")
            {
                entries.Add(new TurnEntry(id, TurnEntryKind.UserMessage, ts, Text: text));
            }
            else if (role == "assistant")
            {
                AssistantTextChunk[] chunks = UpdateParagraphChunks(id, text, nowMs, !streaming);
                entries.Add(new TurnEntry(id, TurnEntryKind.AssistantMessage, ts, Text: text, Chunks: chunks));
            }
        }

        if (entries.Count > 0)
        {
            turns.Add(new ThreadTurn("messages", 0, isStreaming ? TurnStatus.Running : TurnStatus.Completed, entries[0].Timestamp, null, null, entries));
        }
    }

    private ThreadTurn MapNestedRun(
        JsonElement runEl,
        int turnIndex,
        Dictionary<string, string> messageTextById,
        long nowMs)
    {
        string turnId = T3JsonParsers.ReadString(runEl, "runId", "turnId", "id") ?? $"turn-{turnIndex}";
        TurnStatus status = ParseTurnStatus(T3JsonParsers.ReadString(runEl, "status", "state"));
        DateTimeOffset startedAt = T3JsonParsers.ReadTimestamp(runEl, "startedAt", "createdAt") ?? DateTimeOffset.UtcNow;
        DateTimeOffset? completedAt = T3JsonParsers.ReadTimestamp(runEl, "completedAt", "finishedAt", "endedAt");

        if (T3JsonParsers.TryGetArray(runEl, out JsonElement itemsArr, "items", "entries", "events"))
        {
            return MapItemsIntoTurn(turnId, turnIndex, status, startedAt, completedAt, itemsArr.EnumerateArray(), messageTextById, nowMs);
        }

        return new ThreadTurn(turnId, turnIndex, status, startedAt, completedAt, null, Array.Empty<TurnEntry>());
    }

    private ThreadTurn MapItemsIntoTurn(
        string turnId,
        int turnIndex,
        TurnStatus status,
        DateTimeOffset startedAt,
        DateTimeOffset? completedAt,
        IEnumerable<JsonElement> items,
        Dictionary<string, string> messageTextById,
        long nowMs)
    {
        var entries = new List<TurnEntry>();
        var pendingToolGroup = new List<ToolStepItem>();
        int groupIndex = 0;

        foreach (JsonElement itemEl in items)
        {
            string entryId = T3JsonParsers.ReadString(itemEl, "itemId", "id") ?? $"{turnId}-item-{entries.Count}";
            string rawType = (T3JsonParsers.ReadString(itemEl, "type", "kind") ?? string.Empty).ToLowerInvariant();
            DateTimeOffset ts = T3JsonParsers.ReadTimestamp(itemEl, "startedAt", "timestamp", "createdAt", "updatedAt") ?? startedAt;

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
                    string intent = (T3JsonParsers.ReadString(itemEl, "inputIntent") ?? string.Empty).ToLowerInvariant();
                    bool isSteered = intent == "steer" || (T3JsonParsers.ReadBool(itemEl, "isSteered", "steered") ?? false);
                    entries.Add(new TurnEntry(
                        entryId,
                        isSteered ? TurnEntryKind.SteeredMessage : TurnEntryKind.UserMessage,
                        ts,
                        Text: ExtractText(itemEl, messageTextById)));
                    break;

                case "reasoning":
                    string reasoning = ExtractText(itemEl, messageTextById);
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
                    string markdown = ExtractText(itemEl, messageTextById);
                    if (string.IsNullOrWhiteSpace(markdown))
                    {
                        break;
                    }

                    bool itemStreaming = T3JsonParsers.ReadBool(itemEl, "streaming") ?? false;
                    bool itemCompleted = !itemStreaming &&
                                         (status != TurnStatus.Running || (T3JsonParsers.ReadBool(itemEl, "completed", "isComplete") ?? true));
                    AssistantTextChunk[] chunks = UpdateParagraphChunks(entryId, markdown, nowMs, itemCompleted);
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.AssistantMessage,
                        ts,
                        Text: markdown,
                        Chunks: chunks));
                    break;

                case "run_interrupt_result":
                case "run_interrupt_request":
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.SystemNotice,
                        ts,
                        Text: T3JsonParsers.ReadString(itemEl, "message", "text") ?? "Run interrupted"));
                    break;

                case "error":
                    string? nestedFailure = T3JsonParsers.TryGetObject(itemEl, out JsonElement failureObj, "failure")
                        ? T3JsonParsers.ReadString(failureObj, "message", "detail", "code")
                        : null;
                    entries.Add(new TurnEntry(
                        entryId,
                        TurnEntryKind.SystemNotice,
                        ts,
                        Text: nestedFailure ?? T3JsonParsers.ReadString(itemEl, "message", "error", "text") ?? "Run failed",
                        IsError: true));
                    break;

                case "system_notice":
                case "notification":
                    string notice = T3JsonParsers.ReadString(itemEl, "message", "title", "text", "summary") ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(notice))
                    {
                        entries.Add(new TurnEntry(entryId, TurnEntryKind.SystemNotice, ts, Text: notice));
                    }

                    break;

                case "approval_request":
                    string decision = T3JsonParsers.ReadString(itemEl, "decision", "outcome", "status") ?? "Approval";
                    string title = T3JsonParsers.ReadString(itemEl, "prompt", "reason", "title", "command", "requestKind") ?? "Action";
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
            "tool_call" or "dynamic_tool" => InferToolKindFromName(T3JsonParsers.ReadString(itemEl, "toolName", "name")),
            "subagent" => ToolStepKind.Other,
            _ => null,
        };

        if (!kind.HasValue)
        {
            step = null;
            return false;
        }

        string rawStatus = (T3JsonParsers.ReadString(itemEl, "status", "state") ?? "completed").ToLowerInvariant();
        bool failedOutput = T3JsonParsers.ReadBool(itemEl, "outputIndicatesFailure") ?? false;
        ToolStepStatus stepStatus = rawStatus switch
        {
            "running" or "in_progress" or "pending" => ToolStepStatus.Running,
            "error" or "failed" => ToolStepStatus.Error,
            _ => failedOutput ? ToolStepStatus.Error : ToolStepStatus.Done,
        };

        string label = T3JsonParsers.ReadString(
                           itemEl,
                           "description",
                           "input",
                           "command",
                           "fileName",
                           "filePath",
                           "path",
                           "pattern",
                           "query",
                           "title",
                           "toolName",
                           "prompt")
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
        if (T3JsonParsers.TryGetArray(itemEl, out JsonElement arr, "steps", "items", "tasks", "todos"))
        {
            int idx = 0;
            foreach (JsonElement tEl in arr.EnumerateArray())
            {
                string id = T3JsonParsers.ReadString(tEl, "id") ?? $"{entryId}-t{idx}";
                string title = T3JsonParsers.ReadString(tEl, "text", "title", "content") ?? $"Task {idx + 1}";
                string st = (T3JsonParsers.ReadString(tEl, "status", "state") ?? string.Empty).ToLowerInvariant();
                bool done = st is "done" or "completed" || (T3JsonParsers.ReadBool(tEl, "completed", "done") ?? false);
                bool inProgress = !done && st is "in_progress" or "running" or "active";
                tasks.Add(new TaskChecklistItem(id, title, done, inProgress));
                idx++;
            }
        }

        string listTitle = T3JsonParsers.ReadString(itemEl, "explanation", "title", "label") ?? "Tasks";
        return new TurnEntry(entryId, TurnEntryKind.TaskList, ts, Tasks: tasks, TaskListTitle: listTitle);
    }

    private static string ExtractText(JsonElement el, Dictionary<string, string> messageTextById)
    {
        string direct = T3JsonParsers.ReadString(el, "text", "markdown", "content", "message", "summary") ?? string.Empty;
        if (!string.IsNullOrEmpty(direct))
        {
            return direct;
        }

        string? msgId = T3JsonParsers.ReadString(el, "messageId");
        if (!string.IsNullOrWhiteSpace(msgId) && messageTextById.TryGetValue(msgId, out string? restored))
        {
            return restored;
        }

        return string.Empty;
    }

    private static TurnStatus ParseTurnStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return TurnStatus.Completed;
        }

        string lower = raw.ToLowerInvariant();
        if (lower.Contains("running", StringComparison.Ordinal) || lower.Contains("active", StringComparison.Ordinal) || lower.Contains("working", StringComparison.Ordinal) || lower.Contains("starting", StringComparison.Ordinal) || lower.Contains("preparing", StringComparison.Ordinal))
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
