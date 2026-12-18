using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;

namespace VrT3Code.Protocol.Demo;

public sealed record DemoSeedData(
    List<EnvironmentSummary> Environments,
    List<ProjectSummary> Projects,
    List<ProviderSummary> Providers,
    List<ThreadSummary> Threads,
    Dictionary<string, ThreadDetail> ThreadDetails,
    Dictionary<ProviderKind, ProviderUsageSnapshot> UsageByProvider);

public static class DemoSeedFactory
{
    public static DemoSeedData CreateInitialSeed(DateTimeOffset now, long nowMs)
    {
        var environments = new List<EnvironmentSummary>
        {
            new("env-linux", "build-linux", IsLocal: false, IsConnected: true),
            new("env-devbox", "dev-box", IsLocal: true, IsConnected: true),
        };

        var projects = new List<ProjectSummary>
        {
            new("proj-api", "env-linux", "api-server", "AS", "/workspace/api-server", "#8b5cf6"),
            new("proj-wrist", "env-devbox", "vr-overlay", "VR", @"C:\dev\vr-t3code-controller", "#38bdf8"),
            new("proj-web", "env-devbox", "web-client", "WC", @"C:\dev\web-client", "#f97316"),
            new("proj-cli", "env-linux", "cli-tools", "CL", "/workspace/cli-tools", "#34d399"),
        };

        var providers = new List<ProviderSummary>
        {
            new(ProviderKind.Antigravity, "antigravity", "Antigravity", "gemini-2.5-pro", true),
            new(ProviderKind.ClaudeAgent, "claudeAgent", "Claude", "claude-sonnet-4", true),
            new(ProviderKind.Codex, "codex", "Codex", "gpt-5-codex", true),
            new(ProviderKind.Kiro, "kiro", "Kiro", "kiro-auto", true),
            new(ProviderKind.Cursor, "cursor", "Cursor", "cursor-agent", true),
            new(ProviderKind.OpenCode, "opencode", "OpenCode", "opencode-default", true),
        };

        var threads = new List<ThreadSummary>
        {
            new(
                "thr-api",
                "env-linux",
                "build-linux",
                "proj-api",
                "api-server",
                "AS",
                "#8b5cf6",
                "Refactor session token cache",
                ProviderKind.Antigravity,
                "gemini-2.5-pro",
                ThreadActivityStatus.Working,
                now - TimeSpan.FromSeconds(38),
                now,
                0,
                false),
            new(
                "thr-wrist",
                "env-devbox",
                "dev-box",
                "proj-wrist",
                "vr-overlay",
                "VR",
                "#38bdf8",
                "Calibrate wrist panel anchor",
                ProviderKind.ClaudeAgent,
                "claude-sonnet-4",
                ThreadActivityStatus.Working,
                now - TimeSpan.FromSeconds(14),
                now,
                0,
                false),
            new(
                "thr-voice",
                "env-devbox",
                "dev-box",
                "proj-web",
                "web-client",
                "WC",
                "#f97316",
                "Verify voice stream framing",
                ProviderKind.Codex,
                "gpt-5-codex",
                ThreadActivityStatus.Done,
                null,
                now - TimeSpan.FromMinutes(4),
                0,
                false),
            new(
                "thr-cli",
                "env-linux",
                "build-linux",
                "proj-cli",
                "cli-tools",
                "CL",
                "#34d399",
                "Benchmark log parser throughput",
                ProviderKind.Kiro,
                "kiro-auto",
                ThreadActivityStatus.Working,
                now - TimeSpan.FromSeconds(24),
                now - TimeSpan.FromSeconds(1),
                0,
                false),
        };

        var details = new Dictionary<string, ThreadDetail>(StringComparer.Ordinal)
        {
            ["thr-api"] = BuildApiInitialDetail(now, nowMs),
            ["thr-wrist"] = BuildWristInitialDetail(now, nowMs),
            ["thr-voice"] = BuildVoiceSettledDetail(now, nowMs),
            ["thr-cli"] = BuildStoppedDetail(now, nowMs),
        };

        var usage = new Dictionary<ProviderKind, ProviderUsageSnapshot>
        {
            [ProviderKind.Antigravity] = new(
                ProviderKind.Antigravity,
                "Antigravity",
                new[]
                {
                    new UsageLimitWindow("ag-5h", "5h", 38.0, 52.0, now + TimeSpan.FromHours(2) + TimeSpan.FromMinutes(24), TimeSpan.FromHours(5)),
                    new UsageLimitWindow("ag-wk", "Weekly", 27.0, 44.0, now + TimeSpan.FromDays(3) + TimeSpan.FromHours(22), TimeSpan.FromDays(7)),
                },
                now),
            [ProviderKind.ClaudeAgent] = new(
                ProviderKind.ClaudeAgent,
                "Claude",
                new[]
                {
                    new UsageLimitWindow("cl-5h", "5h", 64.0, 58.0, now + TimeSpan.FromHours(2) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(5)),
                    new UsageLimitWindow("cl-wk", "Weekly", 49.0, 46.0, now + TimeSpan.FromDays(3) + TimeSpan.FromHours(16), TimeSpan.FromDays(7)),
                },
                now),
            [ProviderKind.Codex] = new(
                ProviderKind.Codex,
                "Codex",
                new[]
                {
                    new UsageLimitWindow("cx-5h", "5h", 21.0, 35.0, now + TimeSpan.FromHours(3) + TimeSpan.FromMinutes(15), TimeSpan.FromHours(5)),
                    new UsageLimitWindow("cx-wk", "Weekly", 18.0, 41.0, now + TimeSpan.FromDays(4) + TimeSpan.FromHours(3), TimeSpan.FromDays(7)),
                },
                now),
        };

        return new DemoSeedData(environments, projects, providers, threads, details, usage);
    }

    private static ThreadDetail BuildApiInitialDetail(DateTimeOffset now, long nowMs)
    {
        var priorSteps = new[]
        {
            new ToolStepItem("s0-1", ToolStepKind.Read, ToolStepStatus.Done, "Read package.json", "92 lines", now - TimeSpan.FromMinutes(12), now - TimeSpan.FromMinutes(11)),
            new ToolStepItem("s0-2", ToolStepKind.Command, ToolStepStatus.Done, "npm test -- --listTests", "28 test files", now - TimeSpan.FromMinutes(11), now - TimeSpan.FromMinutes(11)),
        };

        var settledTurn = new ThreadTurn(
            "api-t0",
            0,
            TurnStatus.Completed,
            now - TimeSpan.FromMinutes(12),
            now - TimeSpan.FromMinutes(9) - TimeSpan.FromSeconds(18),
            null,
            new TurnEntry[]
            {
                new("api-u0", TurnEntryKind.UserMessage, now - TimeSpan.FromMinutes(12), Text: "Check where session cache invalidation diverges between auth middleware and handlers."),
                new("api-r0", TurnEntryKind.Reasoning, now - TimeSpan.FromMinutes(11), Text: "Located duplicate TTL eviction logic in auth_middleware.ts and session_cache.ts."),
                new("api-tg0", TurnEntryKind.ToolGroup, now - TimeSpan.FromMinutes(10), ToolSteps: priorSteps, ToolSummaryLabel: ToolGroupAccumulator.BuildSummaryLabel(priorSteps)),
                new("api-a0", TurnEntryKind.AssistantMessage, now - TimeSpan.FromMinutes(9),
                    Text: "Found duplicate TTL checks in `session_cache.ts` and `auth_middleware.ts`. Ready to consolidate both into `token_store.ts`.",
                    Chunks: ParagraphChunkSplitter.SplitImmediate("Found duplicate TTL checks in `session_cache.ts` and `auth_middleware.ts`. Ready to consolidate both into `token_store.ts`.", nowMs - 2000)),
            });

        var tasks = new[]
        {
            new TaskChecklistItem("t1", "Audit session cache lookup paths", true, false),
            new TaskChecklistItem("t2", "Map shared token expiry rules", true, false),
            new TaskChecklistItem("t3", "Extract token_store.ts helper", false, true),
            new TaskChecklistItem("t4", "Update auth middleware call sites", false, false),
            new TaskChecklistItem("t5", "Pass session_cache unit tests", false, false),
            new TaskChecklistItem("t6", "Verify staging cache integration suite", false, false),
        };

        var activeTurn = new ThreadTurn(
            "api-t1",
            1,
            TurnStatus.Running,
            now - TimeSpan.FromSeconds(38),
            null,
            null,
            new TurnEntry[]
            {
                new("api-u1", TurnEntryKind.UserMessage, now - TimeSpan.FromSeconds(38), Text: "Refactor auth middleware and session cache to share token_store.ts and verify tests."),
                new("api-tasks", TurnEntryKind.TaskList, now - TimeSpan.FromSeconds(30), Tasks: tasks, TaskListTitle: "Consolidate auth session cache"),
            });

        return new ThreadDetail("thr-api", new[] { settledTurn, activeTurn }, true, now);
    }

    private static ThreadDetail BuildWristInitialDetail(DateTimeOffset now, long nowMs)
    {
        var activeTurn = new ThreadTurn(
            "wrist-t0",
            0,
            TurnStatus.Running,
            now - TimeSpan.FromSeconds(14),
            null,
            null,
            new TurnEntry[]
            {
                new("wrist-u0", TurnEntryKind.UserMessage, now - TimeSpan.FromSeconds(14), Text: "Tune the left-wrist OpenVR anchor curvature and ask before locking glance-fade and OSC defaults."),
            });

        return new ThreadDetail("thr-wrist", new[] { activeTurn }, true, now);
    }

    private static ThreadDetail BuildVoiceSettledDetail(DateTimeOffset now, long nowMs)
    {
        var steps = new[]
        {
            new ToolStepItem("v1", ToolStepKind.Read, ToolStepStatus.Done, "Read src/voice/ws_stream.ts", "218 lines", now - TimeSpan.FromMinutes(6), now - TimeSpan.FromMinutes(5)),
            new ToolStepItem("v2", ToolStepKind.Read, ToolStepStatus.Done, "Read src/voice/protocol.ts", "164 lines", now - TimeSpan.FromMinutes(5), now - TimeSpan.FromMinutes(5)),
            new ToolStepItem("v3", ToolStepKind.Command, ToolStepStatus.Done, "npm test -- voice_stream", "42 passed", now - TimeSpan.FromMinutes(5), now - TimeSpan.FromMinutes(4)),
        };

        const string answer = "Verified `/ws/voice` accepts a `start` frame with `audioEncoding: \"pcm16\"` and `partialText: true`, waits for `{ \"type\": \"ready\" }`, and consumes 16kHz mono PCM16 binary frames up to 64 KiB each.\n\nAuthentication uses a short-lived media ticket from `POST /api/auth/websocket-ticket/media` passed via `?wsTicket=...`.";

        var turn = new ThreadTurn(
            "voice-t0",
            0,
            TurnStatus.Completed,
            now - TimeSpan.FromMinutes(6),
            now - TimeSpan.FromMinutes(4),
            null,
            new TurnEntry[]
            {
                new("voice-u0", TurnEntryKind.UserMessage, now - TimeSpan.FromMinutes(6), Text: "Verify the exact /ws/voice PCM16 streaming frame format and media ticket route."),
                new("voice-r0", TurnEntryKind.Reasoning, now - TimeSpan.FromMinutes(5), Text: "Verified binary frame size cap (64 KiB) and media ticket exchange path."),
                new("voice-tg0", TurnEntryKind.ToolGroup, now - TimeSpan.FromMinutes(5), ToolSteps: steps, ToolSummaryLabel: ToolGroupAccumulator.BuildSummaryLabel(steps)),
                new("voice-a0", TurnEntryKind.AssistantMessage, now - TimeSpan.FromMinutes(4), Text: answer, Chunks: ParagraphChunkSplitter.SplitImmediate(answer, nowMs - 2000)),
            });

        return new ThreadDetail("thr-voice", new[] { turn }, false, now);
    }

    private static ThreadDetail BuildStoppedDetail(DateTimeOffset now, long nowMs)
    {
        var turn = new ThreadTurn(
            "cli-t0",
            0,
            TurnStatus.Running,
            now - TimeSpan.FromSeconds(24),
            null,
            null,
            new TurnEntry[]
            {
                new("cli-u0", TurnEntryKind.UserMessage, now - TimeSpan.FromSeconds(24), Text: "Benchmark streaming JSON log parser throughput on 100 MB fixtures."),
                new("cli-a0", TurnEntryKind.AssistantMessage, now - TimeSpan.FromSeconds(10),
                    Text: "Captured baseline throughput at `410 MB/s` single-threaded before switching to pooled buffers.",
                    Chunks: ParagraphChunkSplitter.SplitImmediate("Captured baseline throughput at `410 MB/s` single-threaded before switching to pooled buffers.", nowMs - 2000)),
            });

        return new ThreadDetail("thr-cli", new[] { turn }, true, now);
    }
}
