using VrT3Code.Domain.Models;

namespace VrT3Code.Protocol.Demo;

public enum DemoStepAction
{
    AddReasoning = 0,
    StartLiveTool = 1,
    FinishLiveToolIntoGroup = 2,
    UpdateTaskProgress = 3,
    AppendAssistantParagraph = 4,
    EmitPendingApproval = 5,
    EmitPendingQuestion = 6,
    CompleteTurn = 7,
}

public sealed record DemoScriptStep(
    int DelayMs,
    DemoStepAction Action,
    string? Text = null,
    ToolStepKind ToolKind = ToolStepKind.Read,
    ToolStepStatus ToolResultStatus = ToolStepStatus.Done,
    string? ToolDetail = null,
    int? CompletedTaskCount = null,
    PendingInputItem? PendingRequest = null);

/// <summary>
/// Generic multi-minute scripted demo turns featuring interleaved assistant replies,
/// growing tool groups, failed-then-retried test runs, task progression, and pending inputs.
/// </summary>
public static class DemoScripts
{
    public static IReadOnlyList<DemoScriptStep> BuildCacheRefactorScript(string threadId) => new DemoScriptStep[]
    {
        new(1800, DemoStepAction.AddReasoning, "Inspecting session store invalidation paths across auth middleware and HTTP handlers."),
        new(1400, DemoStepAction.StartLiveTool, "Read src/auth/session_cache.ts", ToolStepKind.Read),
        new(2200, DemoStepAction.FinishLiveToolIntoGroup, "Read src/auth/session_cache.ts", ToolStepKind.Read, ToolStepStatus.Done, "318 lines"),
        new(1100, DemoStepAction.StartLiveTool, "Read src/http/auth_middleware.ts", ToolStepKind.Read),
        new(2000, DemoStepAction.FinishLiveToolIntoGroup, "Read src/http/auth_middleware.ts", ToolStepKind.Read, ToolStepStatus.Done, "244 lines"),
        new(1600, DemoStepAction.UpdateTaskProgress, CompletedTaskCount: 3),
        new(1200, DemoStepAction.AppendAssistantParagraph, "Found two separate TTL eviction paths between `src/auth/session_cache.ts` and `src/http/auth_middleware.ts`. Both deserialize the same session payload on every cache hit."),
        new(1500, DemoStepAction.AppendAssistantParagraph, "- Moving key normalization and expiry checks into `src/auth/token_store.ts` removes 140 lines of duplicate code.\n- Keeping sliding refresh inside the store avoids race conditions during concurrent token rotation."),
        new(2400, DemoStepAction.AddReasoning, "Extracting token_store.ts, updating middleware call sites, and running the session unit tests."),
        new(1300, DemoStepAction.StartLiveTool, "Edit src/auth/token_store.ts", ToolStepKind.Edit),
        new(2600, DemoStepAction.FinishLiveToolIntoGroup, "Edit src/auth/token_store.ts", ToolStepKind.Edit, ToolStepStatus.Done, "+88 / -0"),
        new(1200, DemoStepAction.StartLiveTool, "Edit src/http/auth_middleware.ts", ToolStepKind.Edit),
        new(2400, DemoStepAction.FinishLiveToolIntoGroup, "Edit src/http/auth_middleware.ts", ToolStepKind.Edit, ToolStepStatus.Done, "+16 / -94"),
        new(1500, DemoStepAction.StartLiveTool, "npm test -- session_cache", ToolStepKind.Command),
        new(3800, DemoStepAction.FinishLiveToolIntoGroup, "npm test -- session_cache", ToolStepKind.Command, ToolStepStatus.Error, "1/14 failed: expired_refresh_race returned stale entry"),
        new(1600, DemoStepAction.AppendAssistantParagraph, "Hit a failure on `expired_refresh_race`: the unified store read the cached TTL before acquiring the refresh lock. Tightening the lock scope and re-running the test suite."),
        new(1800, DemoStepAction.StartLiveTool, "Edit src/auth/token_store.ts", ToolStepKind.Edit),
        new(2600, DemoStepAction.FinishLiveToolIntoGroup, "Edit src/auth/token_store.ts", ToolStepKind.Edit, ToolStepStatus.Done, "+9 / -4"),
        new(1400, DemoStepAction.UpdateTaskProgress, CompletedTaskCount: 5),
        new(1600, DemoStepAction.StartLiveTool, "npm test -- session_cache", ToolStepKind.Command),
        new(4200, DemoStepAction.FinishLiveToolIntoGroup, "npm test -- session_cache", ToolStepKind.Command, ToolStepStatus.Done, "14/14 passed in 2.4s"),
        new(1500, DemoStepAction.AppendAssistantParagraph, "All 14 `session_cache` tests pass, including the concurrent refresh race case. Next I need to run the integration load test against the staging database."),
        new(2200, DemoStepAction.EmitPendingApproval, PendingRequest: new PendingInputItem(
            RequestId: "req-demo-approval-build",
            ArrivalSequence: 0,
            Kind: PendingRequestKind.Approval,
            ThreadId: threadId,
            ThreadTitle: "Refactor session token cache",
            ProjectName: "api-server",
            ProjectMonogram: "AS",
            ProjectAccentHex: "#8b5cf6",
            EnvironmentName: "build-linux",
            Provider: ProviderKind.Antigravity,
            CreatedAt: DateTimeOffset.UtcNow,
            ApprovalTitle: "Run shell command",
            ApprovalKindLabel: "command",
            ApprovalCommandOrPath: "npm run test:integration -- --suite=auth-cache --concurrency=32",
            ApprovalDetail: "Runs auth cache integration suite on build-linux (~30s).")),
        new(2500, DemoStepAction.StartLiveTool, "npm run test:integration -- --suite=auth-cache", ToolStepKind.Command),
        new(5200, DemoStepAction.FinishLiveToolIntoGroup, "npm run test:integration -- --suite=auth-cache", ToolStepKind.Command, ToolStepStatus.Done, "38/38 passed, p99 latency 1.8ms"),
        new(1600, DemoStepAction.UpdateTaskProgress, CompletedTaskCount: 6),
        new(1400, DemoStepAction.AppendAssistantParagraph, "Integration suite passed with zero cache misses during token rotation and p99 read latency down from `3.1ms` to `1.8ms`."),
        new(1800, DemoStepAction.CompleteTurn),
    };

    public static IReadOnlyList<DemoScriptStep> BuildOverlayAnchorScript(string threadId) => new DemoScriptStep[]
    {
        new(2600, DemoStepAction.AddReasoning, "Checking left-hand controller wrist transform and curvature alignment."),
        new(1800, DemoStepAction.StartLiveTool, "Read src/VrT3Code.VrRuntime/OpenVr/OpenVrOverlayHost.cs", ToolStepKind.Read),
        new(2400, DemoStepAction.FinishLiveToolIntoGroup, "Read src/VrT3Code.VrRuntime/OpenVr/OpenVrOverlayHost.cs", ToolStepKind.Read, ToolStepStatus.Done, "194 lines"),
        new(1500, DemoStepAction.AppendAssistantParagraph, "Checked `SetOverlayTransformTrackedDeviceRelative` against the left controller pose. Curvature `0.18` at `0.24m` width keeps thread titles readable without clipping."),
        new(2600, DemoStepAction.EmitPendingQuestion, PendingRequest: new PendingInputItem(
            RequestId: "req-demo-question-anchor",
            ArrivalSequence: 0,
            Kind: PendingRequestKind.UserInput,
            ThreadId: threadId,
            ThreadTitle: "Calibrate wrist panel anchor",
            ProjectName: "vr-overlay",
            ProjectMonogram: "VR",
            ProjectAccentHex: "#38bdf8",
            EnvironmentName: "dev-box",
            Provider: ProviderKind.ClaudeAgent,
            CreatedAt: DateTimeOffset.UtcNow,
            Questions: new[]
            {
                new PendingQuestion(
                    QuestionId: "q-glance-mode",
                    Header: "Glance visibility",
                    Prompt: "How should the wrist overlay handle glance fade when a pending approval arrives?",
                    Options: new[]
                    {
                        new QuestionOption("opt-keep-fade", "Keep normal glance fade", "Only appear when looking at your wrist"),
                        new QuestionOption("opt-subtle-pill", "Pin subtle status pill", "Show compact unread indicator until glanced"),
                        new QuestionOption("opt-always-on", "Stay visible until answered", "Force wrist overlay visible while pending"),
                    },
                    MultiSelect: false,
                    AllowCustomAnswer: true),
                new PendingQuestion(
                    QuestionId: "q-vrc-osc",
                    Header: "VRChat OSC mute",
                    Prompt: "Which VRChat OSC mute behavior should be the default during voice dictation?",
                    Options: new[]
                    {
                        new QuestionOption("opt-auto-mute", "Auto-mute while recording"),
                        new QuestionOption("opt-require-muted", "Require VRChat already muted"),
                        new QuestionOption("opt-off", "Off (no OSC messages)"),
                    },
                    MultiSelect: false,
                    AllowCustomAnswer: false),
            })),
        new(2400, DemoStepAction.StartLiveTool, "Edit src/VrT3Code.Domain/Spatial/GlanceFadeModel.cs", ToolStepKind.Edit),
        new(2800, DemoStepAction.FinishLiveToolIntoGroup, "Edit src/VrT3Code.Domain/Spatial/GlanceFadeModel.cs", ToolStepKind.Edit, ToolStepStatus.Done, "+18 / -4"),
        new(1800, DemoStepAction.AppendAssistantParagraph, "Applied your glance-fade and VRChat OSC defaults and verified all unit tests pass."),
        new(1500, DemoStepAction.CompleteTurn),
    };

    public static IReadOnlyList<DemoScriptStep> BuildQuickBenchmarkScript() => new DemoScriptStep[]
    {
        new(1600, DemoStepAction.StartLiveTool, "cargo bench --bench log_parser", ToolStepKind.Command),
        new(2400, DemoStepAction.FinishLiveToolIntoGroup, "cargo bench --bench log_parser", ToolStepKind.Command, ToolStepStatus.Done, "790 MB/s (+92%)"),
        new(1400, DemoStepAction.AppendAssistantParagraph, "Pooled buffer decoding raised throughput from `410 MB/s` to `790 MB/s` with zero heap allocations per line."),
        new(1100, DemoStepAction.CompleteTurn),
    };
}
