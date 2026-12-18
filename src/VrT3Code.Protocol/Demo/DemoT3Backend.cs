using System.Diagnostics;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;
using VrT3Code.Domain.State;

namespace VrT3Code.Protocol.Demo;

/// <summary>
/// Full-featured offline demo backend mirroring T3 Code's multi-minute interleaved turns,
/// paragraph-chunked streaming, FIFO input overrides, steering, stop/interrupt, and new thread creation.
/// </summary>
public sealed class DemoT3Backend : IT3Backend
{
    private readonly object _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly PendingInputQueue _pendingQueue = new();
    private readonly CancellationTokenSource _cts = new();

    private readonly List<EnvironmentSummary> _environments;
    private readonly List<ProjectSummary> _projects;
    private readonly List<ProviderSummary> _providers;
    private readonly List<ThreadSummary> _threads;
    private readonly Dictionary<string, ThreadDetail> _details;
    private readonly Dictionary<ProviderKind, ProviderUsageSnapshot> _usage;
    private readonly Dictionary<string, DemoThreadRunnerState> _runners = new(StringComparer.Ordinal);

    private BackendSnapshot _snapshot;
    private Task? _simLoopTask;
    private int _entryCounter;

    public DemoT3Backend()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        DemoSeedData seed = DemoSeedFactory.CreateInitialSeed(now, _clock.ElapsedMilliseconds);
        _environments = seed.Environments;
        _projects = seed.Projects;
        _providers = seed.Providers;
        _threads = seed.Threads;
        _details = seed.ThreadDetails;
        _usage = seed.UsageByProvider;

        _runners["thr-api"] = new DemoThreadRunnerState(DemoScripts.BuildCacheRefactorScript("thr-api"), _clock.ElapsedMilliseconds + 900);
        _runners["thr-wrist"] = new DemoThreadRunnerState(DemoScripts.BuildOverlayAnchorScript("thr-wrist"), _clock.ElapsedMilliseconds + 1800);
        _runners["thr-cli"] = new DemoThreadRunnerState(DemoScripts.BuildQuickBenchmarkScript(), _clock.ElapsedMilliseconds + 1400);

        _snapshot = BuildSnapshotLocked();
    }

    public event Action<BackendSnapshot>? SnapshotChanged;

    public BackendSnapshot CurrentSnapshot
    {
        get
        {
            lock (_lock)
            {
                return _snapshot;
            }
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _simLoopTask = Task.Run(() => SimulationLoopAsync(_cts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public Task SubscribeThreadAsync(string threadId, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task DispatchMessageAsync(
        string threadId,
        string text,
        MessageDispatchMode dispatchMode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Task.CompletedTask;
        }

        BackendSnapshot updated;
        lock (_lock)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            long nowMs = _clock.ElapsedMilliseconds;
            int idx = _threads.FindIndex(t => t.ThreadId == threadId);
            if (idx < 0)
            {
                return Task.CompletedTask;
            }

            ThreadSummary thread = _threads[idx];
            ThreadDetail detail = _details.TryGetValue(threadId, out ThreadDetail? existing)
                ? existing
                : new ThreadDetail(threadId, Array.Empty<ThreadTurn>(), false, now);

            var turns = new List<ThreadTurn>(detail.Turns);
            if (thread.Status == ThreadActivityStatus.Working && turns.Count > 0 && turns[^1].Status == TurnStatus.Running)
            {
                ThreadTurn running = turns[^1];
                var entries = new List<TurnEntry>(running.Entries)
                {
                    new(NextId("steer"), TurnEntryKind.SteeredMessage, now, Text: text.Trim()),
                };
                turns[^1] = running with { Entries = entries };
            }
            else
            {
                var newTurn = new ThreadTurn(
                    NextId("turn"),
                    turns.Count,
                    TurnStatus.Running,
                    now,
                    null,
                    null,
                    new[]
                    {
                        new TurnEntry(NextId("user"), TurnEntryKind.UserMessage, now, Text: text.Trim()),
                    });
                turns.Add(newTurn);
                _threads[idx] = thread with
                {
                    Status = ThreadActivityStatus.Working,
                    ActiveTurnStartedAt = now,
                    LastUpdatedAt = now,
                };
                _runners[threadId] = new DemoThreadRunnerState(BuildFollowUpScript(text.Trim()), nowMs + 1100);
            }

            _details[threadId] = new ThreadDetail(threadId, turns, true, now);
            updated = BuildSnapshotLocked();
        }

        SnapshotChanged?.Invoke(updated);
        return Task.CompletedTask;
    }

    public Task InterruptRunAsync(string threadId, CancellationToken cancellationToken)
    {
        BackendSnapshot updated;
        lock (_lock)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            int idx = _threads.FindIndex(t => t.ThreadId == threadId);
            if (idx < 0)
            {
                return Task.CompletedTask;
            }

            _runners.Remove(threadId);
            foreach (PendingInputItem pending in _pendingQueue.Snapshot().Where(p => p.ThreadId == threadId))
            {
                _pendingQueue.Remove(pending.RequestId);
            }

            if (_details.TryGetValue(threadId, out ThreadDetail? detail) && detail.Turns.Count > 0)
            {
                var turns = new List<ThreadTurn>(detail.Turns);
                ThreadTurn last = turns[^1];
                if (last.Status == TurnStatus.Running)
                {
                    var entries = new List<TurnEntry>(last.Entries)
                    {
                        new(NextId("int"), TurnEntryKind.SystemNotice, now, Text: "Run interrupted"),
                    };
                    turns[^1] = last with
                    {
                        Status = TurnStatus.Interrupted,
                        CompletedAt = now,
                        Entries = entries,
                    };
                    _details[threadId] = new ThreadDetail(threadId, turns, false, now);
                }
            }

            _threads[idx] = _threads[idx] with
            {
                Status = ThreadActivityStatus.Stopped,
                ActiveTurnStartedAt = null,
                PendingRequestCount = 0,
                LastUpdatedAt = now,
            };

            updated = BuildSnapshotLocked();
        }

        SnapshotChanged?.Invoke(updated);
        return Task.CompletedTask;
    }

    public Task SettleThreadAsync(string threadId, CancellationToken cancellationToken)
    {
        BackendSnapshot updated;
        lock (_lock)
        {
            int idx = _threads.FindIndex(t => t.ThreadId == threadId);
            if (idx < 0)
            {
                return Task.CompletedTask;
            }

            _runners.Remove(threadId);
            foreach (PendingInputItem pending in _pendingQueue.Snapshot().Where(p => p.ThreadId == threadId))
            {
                _pendingQueue.Remove(pending.RequestId);
            }

            _threads[idx] = _threads[idx] with
            {
                IsSettled = true,
                PendingRequestCount = 0,
                LastUpdatedAt = DateTimeOffset.UtcNow,
            };

            updated = BuildSnapshotLocked();
        }

        SnapshotChanged?.Invoke(updated);
        return Task.CompletedTask;
    }

    public Task RespondApprovalAsync(
        string threadId,
        string requestId,
        ApprovalDecision decision,
        CancellationToken cancellationToken)
    {
        BackendSnapshot updated;
        lock (_lock)
        {
            _pendingQueue.Remove(requestId);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string outcomeLabel = decision switch
            {
                ApprovalDecision.Accept => "Approved: Run shell command",
                ApprovalDecision.AcceptForSession => "Approved (session): Run shell command",
                ApprovalDecision.Decline => "Declined: Run shell command",
                _ => "Cancelled: Run shell command",
            };

            AppendEntryToActiveTurnLocked(threadId, new TurnEntry(NextId("appr"), TurnEntryKind.ApprovalOutcome, now, Text: outcomeLabel));

            if (decision is ApprovalDecision.Decline or ApprovalDecision.Cancel)
            {
                _runners.Remove(threadId);
                CompleteActiveTurnLocked(threadId, TurnStatus.Interrupted, "Approval declined; stopped current step.");
            }
            else if (_runners.TryGetValue(threadId, out DemoThreadRunnerState? runner))
            {
                runner.IsPausedForInput = false;
                runner.NextStepAtMs = _clock.ElapsedMilliseconds + 900;
                SetThreadStatusLocked(threadId, ThreadActivityStatus.Working, pendingDelta: -1);
            }

            updated = BuildSnapshotLocked();
        }

        SnapshotChanged?.Invoke(updated);
        return Task.CompletedTask;
    }

    public Task RespondUserInputAsync(
        string threadId,
        string requestId,
        IReadOnlyDictionary<string, string> answers,
        CancellationToken cancellationToken)
    {
        BackendSnapshot updated;
        lock (_lock)
        {
            _pendingQueue.Remove(requestId);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string summary = string.Join(" · ", answers.Select(kv => kv.Value));
            AppendEntryToActiveTurnLocked(threadId, new TurnEntry(NextId("ans"), TurnEntryKind.ApprovalOutcome, now, Text: $"Answered: {summary}"));

            if (_runners.TryGetValue(threadId, out DemoThreadRunnerState? runner))
            {
                runner.IsPausedForInput = false;
                runner.NextStepAtMs = _clock.ElapsedMilliseconds + 900;
                SetThreadStatusLocked(threadId, ThreadActivityStatus.Working, pendingDelta: -1);
            }

            updated = BuildSnapshotLocked();
        }

        SnapshotChanged?.Invoke(updated);
        return Task.CompletedTask;
    }

    public Task<string?> LaunchThreadAsync(LaunchThreadRequest request, CancellationToken cancellationToken)
    {
        string newThreadId;
        BackendSnapshot updated;
        lock (_lock)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            long nowMs = _clock.ElapsedMilliseconds;
            newThreadId = NextId("thr");

            EnvironmentSummary env = _environments.FirstOrDefault(e => e.EnvironmentId == request.EnvironmentId) ?? _environments[0];
            ProjectSummary proj = _projects.FirstOrDefault(p => p.ProjectId == request.ProjectId) ?? _projects[0];
            ProviderSummary prov = _providers.FirstOrDefault(p => p.Kind == request.Provider) ?? _providers[0];

            string trimmed = request.Prompt.Trim();
            string title = trimmed.Length <= 42 ? trimmed : trimmed[..39].TrimEnd() + "...";

            var summary = new ThreadSummary(
                newThreadId,
                env.EnvironmentId,
                env.Name,
                proj.ProjectId,
                proj.Name,
                proj.Monogram,
                proj.AccentHex,
                title,
                prov.Kind,
                prov.DefaultModel,
                ThreadActivityStatus.Working,
                now,
                now,
                0,
                false);

            _threads.Insert(0, summary);

            var initialTurn = new ThreadTurn(
                NextId("turn"),
                0,
                TurnStatus.Running,
                now,
                null,
                null,
                new[]
                {
                    new TurnEntry(NextId("user"), TurnEntryKind.UserMessage, now, Text: trimmed),
                });

            _details[newThreadId] = new ThreadDetail(newThreadId, new[] { initialTurn }, true, now);
            _runners[newThreadId] = new DemoThreadRunnerState(BuildFollowUpScript(trimmed), nowMs + 1000);
            updated = BuildSnapshotLocked();
        }

        SnapshotChanged?.Invoke(updated);
        return Task.FromResult<string?>(newThreadId);
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        if (_simLoopTask is not null)
        {
            try { await _simLoopTask; } catch { }
        }

        _cts.Dispose();
    }

    private async Task SimulationLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                BackendSnapshot? updated = StepSimulation(_clock.ElapsedMilliseconds);
                if (updated is not null)
                {
                    SnapshotChanged?.Invoke(updated);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Clean shutdown.
        }
    }

    private BackendSnapshot? StepSimulation(long nowMs)
    {
        lock (_lock)
        {
            bool changed = false;
            foreach (string threadId in _runners.Keys.ToArray())
            {
                DemoThreadRunnerState runner = _runners[threadId];
                if (runner.IsPausedForInput || nowMs < runner.NextStepAtMs)
                {
                    continue;
                }

                if (runner.StepIndex >= runner.Steps.Count)
                {
                    _runners.Remove(threadId);
                    continue;
                }

                DemoScriptStep step = runner.Steps[runner.StepIndex++];
                ApplyScriptStepLocked(threadId, runner, step, nowMs);
                changed = true;

                if (!runner.IsPausedForInput && runner.StepIndex < runner.Steps.Count)
                {
                    runner.NextStepAtMs = nowMs + runner.Steps[runner.StepIndex].DelayMs;
                }
            }

            return changed ? BuildSnapshotLocked() : null;
        }
    }

    private void ApplyScriptStepLocked(string threadId, DemoThreadRunnerState runner, DemoScriptStep step, long nowMs)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        switch (step.Action)
        {
            case DemoStepAction.AddReasoning:
                AppendEntryToActiveTurnLocked(threadId, new TurnEntry(NextId("reason"), TurnEntryKind.Reasoning, now, Text: step.Text));
                break;

            case DemoStepAction.StartLiveTool:
                var runningStep = new ToolStepItem(NextId("step"), step.ToolKind, ToolStepStatus.Running, step.Text ?? "Running tool", null, now, null);
                AppendEntryToActiveTurnLocked(threadId, new TurnEntry(NextId("live"), TurnEntryKind.LiveTool, now, Text: step.Text, ToolSteps: new[] { runningStep }));
                break;

            case DemoStepAction.FinishLiveToolIntoGroup:
                FinishLiveToolLocked(threadId, step, now);
                break;

            case DemoStepAction.UpdateTaskProgress:
                UpdateTaskProgressLocked(threadId, step.CompletedTaskCount ?? 0);
                break;

            case DemoStepAction.AppendAssistantParagraph:
                AppendAssistantChunkLocked(threadId, step.Text ?? string.Empty, now, nowMs);
                break;

            case DemoStepAction.EmitPendingApproval when step.PendingRequest is not null:
                _pendingQueue.EnqueueOrUpdate(step.PendingRequest with { CreatedAt = now });
                runner.IsPausedForInput = true;
                SetThreadStatusLocked(threadId, ThreadActivityStatus.NeedsApproval, pendingDelta: 1);
                break;

            case DemoStepAction.EmitPendingQuestion when step.PendingRequest is not null:
                _pendingQueue.EnqueueOrUpdate(step.PendingRequest with { CreatedAt = now });
                runner.IsPausedForInput = true;
                SetThreadStatusLocked(threadId, ThreadActivityStatus.NeedsInput, pendingDelta: 1);
                break;

            case DemoStepAction.CompleteTurn:
                _runners.Remove(threadId);
                CompleteActiveTurnLocked(threadId, TurnStatus.Completed, null);
                break;
        }
    }

    private void FinishLiveToolLocked(string threadId, DemoScriptStep step, DateTimeOffset now)
    {
        if (!_details.TryGetValue(threadId, out ThreadDetail? detail) || detail.Turns.Count == 0)
        {
            return;
        }

        var turns = new List<ThreadTurn>(detail.Turns);
        ThreadTurn active = turns[^1];
        var entries = new List<TurnEntry>(active.Entries);

        if (entries.Count > 0 && entries[^1].Kind == TurnEntryKind.LiveTool)
        {
            entries.RemoveAt(entries.Count - 1);
        }

        var completedItem = new ToolStepItem(
            NextId("tool"),
            step.ToolKind,
            step.ToolResultStatus,
            step.Text ?? "Tool",
            step.ToolDetail,
            now - TimeSpan.FromSeconds(2),
            now);

        if (entries.Count > 0 && entries[^1].Kind == TurnEntryKind.ToolGroup && entries[^1].ToolSteps is { } prevSteps)
        {
            var merged = new List<ToolStepItem>(prevSteps) { completedItem };
            entries[^1] = entries[^1] with
            {
                ToolSteps = merged,
                ToolSummaryLabel = ToolGroupAccumulator.BuildSummaryLabel(merged),
                IsError = ToolGroupAccumulator.HasAnyError(merged),
            };
        }
        else
        {
            var single = new[] { completedItem };
            entries.Add(new TurnEntry(
                NextId("tg"),
                TurnEntryKind.ToolGroup,
                now,
                ToolSteps: single,
                ToolSummaryLabel: ToolGroupAccumulator.BuildSummaryLabel(single),
                IsError: ToolGroupAccumulator.HasAnyError(single)));
        }

        turns[^1] = active with { Entries = entries };
        _details[threadId] = detail with { Turns = turns, LastSyncedAt = now };
    }

    private void UpdateTaskProgressLocked(string threadId, int completedCount)
    {
        if (!_details.TryGetValue(threadId, out ThreadDetail? detail) || detail.Turns.Count == 0)
        {
            return;
        }

        var turns = new List<ThreadTurn>(detail.Turns);
        ThreadTurn active = turns[^1];
        var entries = new List<TurnEntry>(active.Entries);

        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (entries[i].Kind == TurnEntryKind.TaskList && entries[i].Tasks is { } tasks)
            {
                var updatedTasks = new List<TaskChecklistItem>(tasks.Count);
                for (int t = 0; t < tasks.Count; t++)
                {
                    updatedTasks.Add(tasks[t] with
                    {
                        IsCompleted = t < completedCount,
                        IsInProgress = t == completedCount,
                    });
                }

                entries[i] = entries[i] with { Tasks = updatedTasks };
                break;
            }
        }

        turns[^1] = active with { Entries = entries };
        _details[threadId] = detail with { Turns = turns, LastSyncedAt = DateTimeOffset.UtcNow };
    }

    private void AppendAssistantChunkLocked(string threadId, string markdown, DateTimeOffset now, long nowMs)
    {
        if (!_details.TryGetValue(threadId, out ThreadDetail? detail) || detail.Turns.Count == 0)
        {
            return;
        }

        var turns = new List<ThreadTurn>(detail.Turns);
        ThreadTurn active = turns[^1];
        var entries = new List<TurnEntry>(active.Entries);
        var newChunk = new AssistantTextChunk(NextId("chunk"), markdown.Trim(), nowMs);

        if (entries.Count > 0 && entries[^1].Kind == TurnEntryKind.AssistantMessage)
        {
            TurnEntry last = entries[^1];
            var chunks = new List<AssistantTextChunk>(last.Chunks ?? Array.Empty<AssistantTextChunk>()) { newChunk };
            string combined = string.IsNullOrEmpty(last.Text) ? markdown : $"{last.Text}\n\n{markdown}";
            entries[^1] = last with { Text = combined, Chunks = chunks, Timestamp = now };
        }
        else
        {
            entries.Add(new TurnEntry(
                NextId("asst"),
                TurnEntryKind.AssistantMessage,
                now,
                Text: markdown,
                Chunks: new[] { newChunk }));
        }

        turns[^1] = active with { Entries = entries };
        _details[threadId] = detail with { Turns = turns, LastSyncedAt = now };
    }

    private void AppendEntryToActiveTurnLocked(string threadId, TurnEntry entry)
    {
        if (!_details.TryGetValue(threadId, out ThreadDetail? detail) || detail.Turns.Count == 0)
        {
            return;
        }

        var turns = new List<ThreadTurn>(detail.Turns);
        ThreadTurn active = turns[^1];
        var entries = new List<TurnEntry>(active.Entries) { entry };
        turns[^1] = active with { Entries = entries };
        _details[threadId] = detail with { Turns = turns, LastSyncedAt = DateTimeOffset.UtcNow };
    }

    private void CompleteActiveTurnLocked(string threadId, TurnStatus finalStatus, string? noticeText)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (_details.TryGetValue(threadId, out ThreadDetail? detail) && detail.Turns.Count > 0)
        {
            var turns = new List<ThreadTurn>(detail.Turns);
            ThreadTurn active = turns[^1];
            var entries = new List<TurnEntry>(active.Entries);
            if (!string.IsNullOrWhiteSpace(noticeText))
            {
                entries.Add(new TurnEntry(NextId("notice"), TurnEntryKind.SystemNotice, now, Text: noticeText));
            }

            turns[^1] = active with
            {
                Status = finalStatus,
                CompletedAt = now,
                Entries = entries,
            };

            _details[threadId] = new ThreadDetail(threadId, turns, false, now);
        }

        ThreadActivityStatus status = finalStatus == TurnStatus.Interrupted
            ? ThreadActivityStatus.Stopped
            : ThreadActivityStatus.Done;
        SetThreadStatusLocked(threadId, status, pendingDelta: 0, clearStarted: true);
    }

    private void SetThreadStatusLocked(string threadId, ThreadActivityStatus status, int pendingDelta, bool clearStarted = false)
    {
        int idx = _threads.FindIndex(t => t.ThreadId == threadId);
        if (idx < 0)
        {
            return;
        }

        ThreadSummary current = _threads[idx];
        _threads[idx] = current with
        {
            Status = status,
            PendingRequestCount = Math.Max(0, current.PendingRequestCount + pendingDelta),
            ActiveTurnStartedAt = clearStarted ? null : current.ActiveTurnStartedAt,
            LastUpdatedAt = DateTimeOffset.UtcNow,
        };
    }

    private static DemoScriptStep[] BuildFollowUpScript(string prompt) => new DemoScriptStep[]
    {
        new(1200, DemoStepAction.AddReasoning, $"Planning changes requested: \"{prompt}\""),
        new(1100, DemoStepAction.StartLiveTool, "Search workspace files", ToolStepKind.Search),
        new(2000, DemoStepAction.FinishLiveToolIntoGroup, "Search workspace files", ToolStepKind.Search, ToolStepStatus.Done, "6 matches"),
        new(1300, DemoStepAction.AppendAssistantParagraph, $"Reviewed the relevant modules for `{prompt}` and prepared the targeted update."),
        new(1600, DemoStepAction.StartLiveTool, "dotnet test -c Release", ToolStepKind.Command),
        new(2400, DemoStepAction.FinishLiveToolIntoGroup, "dotnet test -c Release", ToolStepKind.Command, ToolStepStatus.Done, "All tests passed"),
        new(1400, DemoStepAction.AppendAssistantParagraph, "Changes are in place and the test suite is green."),
        new(1200, DemoStepAction.CompleteTurn),
    };

    private BackendSnapshot BuildSnapshotLocked()
    {
        _snapshot = new BackendSnapshot(
            IsConnected: true,
            ConnectionLabel: "Demo (T3 Code Simulation)",
            IsDemoMode: true,
            Environments: _environments.ToArray(),
            Projects: _projects.ToArray(),
            Providers: _providers.ToArray(),
            Threads: _threads.ToArray(),
            ThreadDetails: new Dictionary<string, ThreadDetail>(_details, StringComparer.Ordinal),
            PendingInputs: _pendingQueue.Snapshot(),
            UsageByProvider: new Dictionary<ProviderKind, ProviderUsageSnapshot>(_usage),
            VoiceStatus: new VoiceServiceStatus(
                true,
                true,
                "T3 Code Voice (Demo)",
                null,
                new[]
                {
                    new T3VoiceProviderOption(T3VoiceProviderKind.Environment, "environment", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.Environment), true),
                    new T3VoiceProviderOption(T3VoiceProviderKind.OpenAi, "openai", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.OpenAi), true),
                    new T3VoiceProviderOption(T3VoiceProviderKind.Xai, "xai", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.Xai), true),
                    new T3VoiceProviderOption(T3VoiceProviderKind.OpenRouter, "openrouter", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.OpenRouter), true),
                    new T3VoiceProviderOption(T3VoiceProviderKind.ElevenLabs, "elevenlabs", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.ElevenLabs), true),
                }),
            UpdatedAt: DateTimeOffset.UtcNow);
        return _snapshot;
    }

    private string NextId(string prefix) => $"{prefix}-{Interlocked.Increment(ref _entryCounter)}";

    private sealed class DemoThreadRunnerState
    {
        public DemoThreadRunnerState(IReadOnlyList<DemoScriptStep> steps, long firstStepAtMs)
        {
            Steps = steps;
            NextStepAtMs = firstStepAtMs;
        }

        public IReadOnlyList<DemoScriptStep> Steps { get; }

        public int StepIndex { get; set; }

        public long NextStepAtMs { get; set; }

        public bool IsPausedForInput { get; set; }
    }
}
