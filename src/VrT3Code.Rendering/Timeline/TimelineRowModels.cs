using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;

namespace VrT3Code.Rendering.Timeline;

public enum MeasuredRowKind
{
    UserBubble = 0,
    TurnFoldHeader = 1,
    Reasoning = 2,
    ToolGroup = 3,
    LiveTool = 4,
    TaskList = 5,
    AssistantChunk = 6,
    SystemNotice = 7,
    ApprovalOutcome = 8,
}

public sealed record MeasuredTimelineRow(
    string RowId,
    MeasuredRowKind Kind,
    float Height,
    string? TargetId = null,
    string? Label = null,
    bool IsExpanded = false,
    bool IsSteered = false,
    bool IsError = false,
    bool IsRunning = false,
    long RevealedAtMs = 0,
    IReadOnlyList<string>? PlainLines = null,
    RichTextBlockLayout? RichLayout = null,
    IReadOnlyList<ToolStepItem>? ToolSteps = null,
    IReadOnlyList<TaskChecklistItem>? Tasks = null);

public sealed record MeasuredTimeline(
    IReadOnlyList<MeasuredTimelineRow> Rows,
    float TotalHeight);
