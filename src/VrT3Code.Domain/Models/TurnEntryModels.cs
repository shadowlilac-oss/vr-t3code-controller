namespace VrT3Code.Domain.Models;

public enum TurnEntryKind
{
    UserMessage = 0,
    SteeredMessage = 1,
    Reasoning = 2,
    ToolGroup = 3,
    LiveTool = 4,
    TaskList = 5,
    AssistantMessage = 6,
    SystemNotice = 7,
    ApprovalOutcome = 8,
}

public enum ToolStepKind
{
    Read = 0,
    Edit = 1,
    Command = 2,
    Search = 3,
    Other = 4,
}

public enum ToolStepStatus
{
    Running = 0,
    Done = 1,
    Error = 2,
}

public sealed record ToolStepItem(
    string StepId,
    ToolStepKind Kind,
    ToolStepStatus Status,
    string Label,
    string? Detail,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt);

public sealed record TaskChecklistItem(
    string TaskId,
    string Title,
    bool IsCompleted,
    bool IsInProgress);

public sealed record AssistantTextChunk(
    string ChunkId,
    string MarkdownText,
    long RevealedAtMs);

public sealed record TurnEntry(
    string EntryId,
    TurnEntryKind Kind,
    DateTimeOffset Timestamp,
    string? Text = null,
    IReadOnlyList<AssistantTextChunk>? Chunks = null,
    IReadOnlyList<ToolStepItem>? ToolSteps = null,
    string? ToolSummaryLabel = null,
    IReadOnlyList<TaskChecklistItem>? Tasks = null,
    string? TaskListTitle = null,
    bool IsError = false);
