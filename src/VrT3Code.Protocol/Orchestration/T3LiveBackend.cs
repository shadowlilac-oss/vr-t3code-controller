using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;
using VrT3Code.Domain.State;
using VrT3Code.Protocol.Auth;
using VrT3Code.Protocol.Rpc;
using VrT3Code.Protocol.Voice;

namespace VrT3Code.Protocol.Orchestration;

/// <summary>
/// Production live backend connected strictly to a T3 Code server over HTTP + Effect RPC WebSocket (/ws).
/// Zero direct calls to raw LLM providers.
/// </summary>
public sealed class T3LiveBackend : IT3Backend
{
    private readonly T3AuthClient _authClient;
    private readonly T3CloudVoiceFallbackClient _voiceStatusClient;
    private readonly PendingInputQueue _pendingQueue = new();
    private readonly T3ThreadProjectionMapper _threadMapper = new();
    private readonly object _stateLock = new();
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private EffectRpcWebSocketClient? _rpcClient;
    private Task? _connectionLoopTask;
    private string? _subscribedThreadId;
    private string? _threadSubRequestId;
    private int _shellRefreshState; // 0 = idle, 1 = running, 2 = running + rerun requested
    private int _threadRefreshState;
    private string? _pendingThreadRefreshId;
    private Dictionary<string, string> _activeRunIds = new(StringComparer.Ordinal);
    private Dictionary<string, ThreadDetail> _threadDetails = new(StringComparer.Ordinal);
    private BackendSnapshot _snapshot = BackendSnapshot.Empty;

    public T3LiveBackend(T3AuthClient authClient, T3CloudVoiceFallbackClient voiceStatusClient)
    {
        _authClient = authClient;
        _voiceStatusClient = voiceStatusClient;
    }

    public event Action<BackendSnapshot>? SnapshotChanged;

    public BackendSnapshot CurrentSnapshot
    {
        get
        {
            lock (_stateLock)
            {
                return _snapshot;
            }
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _connectionLoopTask = Task.Run(() => ConnectionSupervisionLoopAsync(_lifetimeCts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task SubscribeThreadAsync(string threadId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(threadId))
        {
            return;
        }

        _subscribedThreadId = threadId;
        await FetchBoundedThreadHttpAsync(threadId, cancellationToken);

        EffectRpcWebSocketClient? rpc = _rpcClient;
        if (rpc is not null && rpc.IsConnected)
        {
            await AttachThreadSubscriptionAsync(rpc, threadId, cancellationToken);
        }
    }

    public async Task DispatchMessageAsync(
        string threadId,
        string text,
        MessageDispatchMode dispatchMode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        JsonObject command = T3CommandBuilder.BuildMessageDispatchCommand(threadId, text.Trim(), dispatchMode);
        await DispatchCommandAsync(command, cancellationToken);
    }

    public async Task InterruptRunAsync(string threadId, CancellationToken cancellationToken)
    {
        string? activeRunId;
        lock (_stateLock)
        {
            _activeRunIds.TryGetValue(threadId, out activeRunId);
        }

        if (!string.IsNullOrWhiteSpace(activeRunId))
        {
            JsonObject cmd = T3CommandBuilder.BuildRunInterruptCommand(threadId, activeRunId, "Interrupted from VR wrist overlay");
            await DispatchCommandAsync(cmd, cancellationToken);
            return;
        }

        EffectRpcWebSocketClient? rpc = _rpcClient;
        if (rpc is not null && rpc.IsConnected)
        {
            await rpc.CallAsync(
                T3CommandBuilder.MethodForceStopThread,
                T3CommandBuilder.BuildForceStopThreadPayload(threadId),
                cancellationToken);
        }
    }

    public async Task SettleThreadAsync(string threadId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(threadId))
        {
            return;
        }

        JsonObject cmd = T3CommandBuilder.BuildSettleThreadCommand(threadId);
        await DispatchCommandAsync(cmd, cancellationToken);
    }

    public async Task RespondApprovalAsync(
        string threadId,
        string requestId,
        ApprovalDecision decision,
        CancellationToken cancellationToken)
    {
        JsonObject cmd = T3CommandBuilder.BuildApprovalResponseCommand(threadId, requestId, decision);
        await DispatchCommandAsync(cmd, cancellationToken);
    }

    public async Task RespondUserInputAsync(
        string threadId,
        string requestId,
        IReadOnlyDictionary<string, string> answers,
        CancellationToken cancellationToken)
    {
        JsonObject cmd = T3CommandBuilder.BuildUserInputResponseCommand(threadId, requestId, answers);
        await DispatchCommandAsync(cmd, cancellationToken);
    }

    public async Task<string?> LaunchThreadAsync(LaunchThreadRequest request, CancellationToken cancellationToken)
    {
        EffectRpcWebSocketClient? rpc = _rpcClient;
        if (rpc is null || !rpc.IsConnected)
        {
            throw new InvalidOperationException("Not connected to T3 Code server.");
        }

        string? defaultModel = CurrentSnapshot.Providers
            .FirstOrDefault(p => p.Kind == request.Provider)?.DefaultModel;

        JsonObject payload = T3CommandBuilder.BuildLaunchThreadPayload(request, defaultModel);
        JsonElement result = await rpc.CallAsync(T3CommandBuilder.MethodLaunchThread, payload, cancellationToken);
        string? newThreadId = T3JsonParsers.ReadString(result, "threadId", "id");

        if (!string.IsNullOrWhiteSpace(newThreadId))
        {
            await SubscribeThreadAsync(newThreadId, cancellationToken);
        }

        return newThreadId;
    }

    public async ValueTask DisposeAsync()
    {
        await _lifetimeCts.CancelAsync();
        if (_rpcClient is not null)
        {
            await _rpcClient.DisposeAsync();
            _rpcClient = null;
        }

        if (_connectionLoopTask is not null)
        {
            try { await _connectionLoopTask; } catch { }
        }

        _lifetimeCts.Dispose();
    }

    private async Task DispatchCommandAsync(JsonObject command, CancellationToken cancellationToken)
    {
        EffectRpcWebSocketClient? rpc = _rpcClient;
        if (rpc is null || !rpc.IsConnected)
        {
            throw new InvalidOperationException("Not connected to T3 Code server.");
        }

        await rpc.CallAsync(T3CommandBuilder.MethodDispatchCommand, command, cancellationToken);
    }

    private async Task ConnectionSupervisionLoopAsync(CancellationToken cancellationToken)
    {
        int backoffMs = 1000;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                UpdateConnectionStatus(false, $"Connecting to {_authClient.Config.ServerUrl.Authority}...");
                T3AuthSession session = await _authClient.EnsureAuthenticatedAsync(cancellationToken);
                if (!session.IsAuthenticated && string.IsNullOrWhiteSpace(session.AccessToken))
                {
                    UpdateConnectionStatus(false, "Token required");
                    await Task.Delay(5000, cancellationToken);
                    continue;
                }

                string? wsTicket = await _authClient.RequestWebSocketTicketAsync(mediaScope: false, cancellationToken);
                Uri wsUri = EffectRpcFrameCodec.BuildRpcWebSocketUri(_authClient.Config, wsTicket);

                await FetchInitialShellHttpAsync(session, cancellationToken);
                VoiceServiceStatus voiceStatus = await _voiceStatusClient.CheckStatusAsync(cancellationToken);
                UpdateVoiceStatus(voiceStatus);

                var rpc = new EffectRpcWebSocketClient();
                var disconnectedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                rpc.Disconnected += _ => disconnectedTcs.TrySetResult();

                await rpc.ConnectAsync(wsUri, session.AccessToken, cancellationToken);
                _rpcClient = rpc;
                backoffMs = 1000;

                UpdateConnectionStatus(true, session.Environment.Label);

                using var connCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                await FetchServerConfigViaRpcAsync(rpc, connCts.Token);
                _ = await rpc.SubscribeAsync(
                    T3CommandBuilder.MethodSubscribeServerConfig,
                    T3CommandBuilder.BuildSubscribeServerConfigPayload(),
                    chunk =>
                    {
                        ApplyServerConfigChunk(chunk);
                        return ValueTask.CompletedTask;
                    },
                    connCts.Token);

                await rpc.SubscribeAsync(
                    T3CommandBuilder.MethodSubscribeShell,
                    T3CommandBuilder.BuildSubscribeShellPayload(),
                    chunk =>
                    {
                        HandleShellStreamChunk(chunk, session, connCts.Token);
                        return ValueTask.CompletedTask;
                    },
                    connCts.Token,
                    onStreamExit: () => disconnectedTcs.TrySetResult());

                if (!string.IsNullOrWhiteSpace(_subscribedThreadId))
                {
                    await AttachThreadSubscriptionAsync(rpc, _subscribedThreadId, connCts.Token);
                }

                Task periodicSync = RunPeriodicShellSyncAsync(session, connCts.Token);

                using CancellationTokenRegistration reg = cancellationToken.Register(() => disconnectedTcs.TrySetCanceled());
                await disconnectedTcs.Task;

                await connCts.CancelAsync();
                try { await periodicSync; } catch { }

                _rpcClient = null;
                await rpc.DisposeAsync();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (HttpRequestException)
            {
                UpdateConnectionStatus(false, "Waiting for T3 Code");
                try
                {
                    await Task.Delay(backoffMs, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                backoffMs = Math.Min(backoffMs * 2, 10000);
            }
            catch (Exception ex)
            {
                string label = ex.Message.Contains("401", StringComparison.Ordinal)
                    ? "Token required"
                    : "Reconnecting to T3 Code";
                UpdateConnectionStatus(false, label);
                try
                {
                    await Task.Delay(backoffMs, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                backoffMs = Math.Min(backoffMs * 2, 15000);
            }
        }
    }

    private async Task AttachThreadSubscriptionAsync(
        EffectRpcWebSocketClient rpc,
        string threadId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_threadSubRequestId))
        {
            try
            {
                await rpc.UnsubscribeAsync(_threadSubRequestId, cancellationToken);
            }
            catch
            {
                // Ignore stale subscription teardown errors.
            }

            _threadSubRequestId = null;
        }

        _threadSubRequestId = await rpc.SubscribeAsync(
            T3CommandBuilder.MethodSubscribeThread,
            T3CommandBuilder.BuildSubscribeThreadPayload(threadId),
            chunk =>
            {
                HandleThreadStreamChunk(threadId, chunk, _lifetimeCts.Token);
                return ValueTask.CompletedTask;
            },
            cancellationToken);
    }

    private async Task FetchInitialShellHttpAsync(T3AuthSession session, CancellationToken cancellationToken)
    {
        try
        {
            using HttpRequestMessage req = _authClient.CreateAuthenticatedRequest(HttpMethod.Get, "/api/orchestration/shell");
            using HttpResponseMessage resp = await _authClient.HttpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return;
            }

            string json = await resp.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(json);
            ApplyShellJson(doc.RootElement, session.Environment.EnvironmentId, session.Environment.Label);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Shell subscription will hydrate state once WS opens.
        }
    }

    private async Task FetchBoundedThreadHttpAsync(string threadId, CancellationToken cancellationToken)
    {
        try
        {
            string path = $"/api/orchestration/threads/{Uri.EscapeDataString(threadId)}/bounded";
            using HttpRequestMessage req = _authClient.CreateAuthenticatedRequest(HttpMethod.Get, path);
            using HttpResponseMessage resp = await _authClient.HttpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return;
            }

            string json = await resp.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(json);
            ApplyThreadJson(threadId, doc.RootElement);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Subscription stream will deliver projection updates.
        }
    }

    private async Task FetchServerConfigViaRpcAsync(EffectRpcWebSocketClient rpc, CancellationToken cancellationToken)
    {
        try
        {
            JsonElement config = await rpc.CallAsync(T3CommandBuilder.MethodServerGetConfig, new JsonObject(), cancellationToken);
            ApplyServerConfigPayload(config);
        }
        catch
        {
            // Server config stream will still deliver providers and usage limits.
        }
    }

    private void ApplyServerConfigChunk(JsonElement chunk)
    {
        if (chunk.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (T3JsonParsers.TryGetObject(chunk, out JsonElement configObj, "config"))
        {
            ApplyServerConfigPayload(configObj);
            return;
        }

        if (T3JsonParsers.TryGetArray(chunk, out _, "providers", "providerInstances", "usageLimitSources"))
        {
            ApplyServerConfigPayload(chunk);
        }
    }

    private void ApplyServerConfigPayload(JsonElement config)
    {
        var usage = T3ShellProjectionMapper.MapServerConfigUsageLimits(config);
        var providers = T3ShellProjectionMapper.MapServerConfigProviders(config);
        if (providers.Count == 0 && usage.Count == 0)
        {
            return;
        }

        BackendSnapshot updated;
        lock (_stateLock)
        {
            var mergedUsage = new Dictionary<ProviderKind, ProviderUsageSnapshot>(_snapshot.UsageByProvider);
            foreach (KeyValuePair<ProviderKind, ProviderUsageSnapshot> kv in usage)
            {
                mergedUsage[kv.Key] = kv.Value;
            }

            updated = _snapshot with
            {
                Providers = providers.Count > 0 ? providers : _snapshot.Providers,
                UsageByProvider = mergedUsage,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            _snapshot = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }

    private void HandleShellStreamChunk(
        JsonElement chunk,
        T3AuthSession session,
        CancellationToken cancellationToken)
    {
        string? kind = T3JsonParsers.ReadString(chunk, "kind");
        if (string.IsNullOrEmpty(kind) || string.Equals(kind, "snapshot", StringComparison.Ordinal))
        {
            // T3 Code emits a follow-up snapshot with resolvedRepositoryIdentityRoots and an empty threads array.
            // Never overwrite hydrated threads with that partial project-identity follow-up.
            if (chunk.ValueKind == JsonValueKind.Object &&
                chunk.TryGetProperty("resolvedRepositoryIdentityRoots", out _) &&
                T3JsonParsers.TryGetObject(chunk, out JsonElement snapObj, "snapshot") &&
                T3JsonParsers.TryGetArray(snapObj, out JsonElement threadsArr, "threads") &&
                threadsArr.GetArrayLength() == 0 &&
                CurrentSnapshot.Threads.Count > 0)
            {
                return;
            }

            ApplyShellJson(chunk, session.Environment.EnvironmentId, session.Environment.Label);
            return;
        }

        if (string.Equals(kind, "synchronized", StringComparison.Ordinal) ||
            string.Equals(kind, "cursor", StringComparison.Ordinal))
        {
            return;
        }

        // Incremental shell update (thread.updated, thread.patched, thread.removed, project.updated/removed).
        // Schedule non-blocking coalesced refresh so Effect RPC Ack is never delayed.
        ScheduleShellRefresh(session, cancellationToken);
    }

    private void HandleThreadStreamChunk(
        string threadId,
        JsonElement chunk,
        CancellationToken cancellationToken)
    {
        string? kind = T3JsonParsers.ReadString(chunk, "kind");
        if (string.IsNullOrEmpty(kind) || string.Equals(kind, "snapshot", StringComparison.Ordinal))
        {
            ApplyThreadJson(threadId, chunk);
            return;
        }

        if (string.Equals(kind, "synchronized", StringComparison.Ordinal) ||
            string.Equals(kind, "cursor", StringComparison.Ordinal))
        {
            return;
        }

        ScheduleThreadRefresh(threadId, cancellationToken);
    }

    private void ScheduleShellRefresh(T3AuthSession session, CancellationToken cancellationToken)
    {
        int prev = Interlocked.CompareExchange(ref _shellRefreshState, 1, 0);
        if (prev != 0)
        {
            Interlocked.Exchange(ref _shellRefreshState, 2);
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await FetchInitialShellHttpAsync(session, cancellationToken);
                    if (Interlocked.CompareExchange(ref _shellRefreshState, 0, 1) == 1)
                    {
                        break;
                    }

                    // Coalesce rapid bursts before running the final trailing sync.
                    Interlocked.Exchange(ref _shellRefreshState, 1);
                    await Task.Delay(100, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Connection closed or disposed.
            }
            finally
            {
                Interlocked.Exchange(ref _shellRefreshState, 0);
            }
        }, CancellationToken.None);
    }

    private void ScheduleThreadRefresh(string threadId, CancellationToken cancellationToken)
    {
        Volatile.Write(ref _pendingThreadRefreshId, threadId);
        int prev = Interlocked.CompareExchange(ref _threadRefreshState, 1, 0);
        if (prev != 0)
        {
            Interlocked.Exchange(ref _threadRefreshState, 2);
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    string? targetId = Volatile.Read(ref _pendingThreadRefreshId);
                    if (!string.IsNullOrWhiteSpace(targetId))
                    {
                        await FetchBoundedThreadHttpAsync(targetId, cancellationToken);
                    }

                    if (Interlocked.CompareExchange(ref _threadRefreshState, 0, 1) == 1)
                    {
                        break;
                    }

                    Interlocked.Exchange(ref _threadRefreshState, 1);
                    await Task.Delay(140, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Connection closed or disposed.
            }
            finally
            {
                Interlocked.Exchange(ref _threadRefreshState, 0);
            }
        }, CancellationToken.None);
    }

    private async Task RunPeriodicShellSyncAsync(T3AuthSession session, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                ScheduleShellRefresh(session, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal connection teardown.
        }
    }

    private void ApplyShellJson(JsonElement element, string envId, string envLabel)
    {
        MappedShellState mapped = T3ShellProjectionMapper.MapShellSnapshot(element, envId, envLabel, _pendingQueue);

        BackendSnapshot updated;
        lock (_stateLock)
        {
            _activeRunIds = new Dictionary<string, string>(mapped.ActiveRunIdByThread, StringComparer.Ordinal);
            var mergedUsage = new Dictionary<ProviderKind, ProviderUsageSnapshot>(_snapshot.UsageByProvider);
            foreach (KeyValuePair<ProviderKind, ProviderUsageSnapshot> kv in mapped.UsageByProvider)
            {
                mergedUsage[kv.Key] = kv.Value;
            }

            updated = _snapshot with
            {
                Environments = mapped.Environments,
                Projects = mapped.Projects,
                Providers = mapped.Providers.Count > 0 ? mapped.Providers : _snapshot.Providers,
                Threads = mapped.Threads,
                PendingInputs = mapped.PendingInputs,
                UsageByProvider = mergedUsage,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            _snapshot = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }

    private void ApplyThreadJson(string threadId, JsonElement element)
    {
        ThreadDetail detail = _threadMapper.MapThreadProjection(threadId, element, _clock.ElapsedMilliseconds);

        BackendSnapshot updated;
        lock (_stateLock)
        {
            _threadDetails = new Dictionary<string, ThreadDetail>(_threadDetails, StringComparer.Ordinal)
            {
                [threadId] = detail,
            };

            updated = _snapshot with
            {
                ThreadDetails = _threadDetails,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            _snapshot = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }

    private void UpdateConnectionStatus(bool connected, string label)
    {
        BackendSnapshot updated;
        lock (_stateLock)
        {
            updated = _snapshot with
            {
                IsConnected = connected,
                ConnectionLabel = label,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            _snapshot = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }

    private void UpdateVoiceStatus(VoiceServiceStatus status)
    {
        BackendSnapshot updated;
        lock (_stateLock)
        {
            updated = _snapshot with
            {
                VoiceStatus = status,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            _snapshot = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }
}
