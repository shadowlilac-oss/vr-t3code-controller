using System.Collections.Concurrent;
using VrT3Code.Audio.Capture;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;
using VrT3Code.Domain.Spatial;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Drawer;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;
using VrT3Code.Rendering.TopBar;
using VrT3Code.VrRuntime.Graphics;

namespace VrT3Code.App.Controller;

/// <summary>
/// Frame-driven controller connecting backend snapshots, pointer input, scroll physics,
/// SkiaSharp TopBar/Drawer renderers, and the active runtime host (SteamVR or Desktop Preview).
/// </summary>
public sealed class OverlayApplicationLoop : IAsyncDisposable
{
    private readonly IT3Backend _backend;
    private readonly VoicePipelineCoordinator _voice;
    private readonly IOverlayRuntimeHost _host;
    private readonly PanelActionDispatcher _dispatcher;
    private readonly TopBarRenderer _topBarRenderer = new();
    private readonly DrawerRenderer _drawerRenderer = new();
    private readonly HitZoneRegistry _topHitZones = new();
    private readonly HitZoneRegistry _drawerHitZones = new();
    private readonly ScrollPhysics _topCardsScroll = new();
    private readonly ScrollPhysics _feedScroll = new();
    private readonly ThreadCardAnimator _cardAnimator = new();
    private readonly ConcurrentQueue<PanelPointerInput> _pointerQueue = new();
    private readonly T3Fonts _fonts = new();
    private readonly SkiaFrameSurface _topSurface = new(PanelMetrics.TopBarWidth, PanelMetrics.TopBarHeight);
    private readonly SkiaFrameSurface _drawerSurface = new(PanelMetrics.DrawerWidth, PanelMetrics.DrawerHeight);
    private readonly object _stateLock = new();

    private OverlayUiState _uiState;
    private string? _hoveredTopZoneId;
    private string? _hoveredDrawerZoneId;
    private PointerCursorState _topPointerCursor = PointerCursorState.Hidden;
    private PointerCursorState _drawerPointerCursor = PointerCursorState.Hidden;
    private string? _subscribedThreadId;

    public OverlayApplicationLoop(
        IT3Backend backend,
        VoicePipelineCoordinator voice,
        IOverlayRuntimeHost host,
        UsageLimitsMode initialLimitsMode)
    {
        _backend = backend;
        _voice = voice;
        _host = host;
        _dispatcher = new PanelActionDispatcher(backend, voice, _feedScroll);
        _uiState = OverlayUiState.Initial with { LimitsMode = initialLimitsMode };

        _backend.SnapshotChanged += OnBackendSnapshotChanged;
        _voice.StateChanged += OnVoiceStateChanged;
    }

    public event Action<BackendSnapshot>? SnapshotObserved;

    public BackendSnapshot CurrentSnapshot => _backend.CurrentSnapshot;

    public string HostModeName => _host.ModeName;

    public IReadOnlyList<AudioInputDeviceInfo> ListMicrophones() => _voice.ListInputDevices();

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await _backend.StartAsync(cancellationToken);
        BackendSnapshot initial = _backend.CurrentSnapshot;
        ReconcileState(initial);
        SnapshotObserved?.Invoke(initial);

        await _host.RunAsync(
            (dt, nowMs, sink) => TickAsync(dt, nowMs, sink, cancellationToken),
            input => _pointerQueue.Enqueue(input),
            cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _backend.SnapshotChanged -= OnBackendSnapshotChanged;
        _voice.StateChanged -= OnVoiceStateChanged;

        _topSurface.Dispose();
        _drawerSurface.Dispose();
        _fonts.Dispose();

        await _host.DisposeAsync();
        await _voice.DisposeAsync();
        await _backend.DisposeAsync();
    }

    private async ValueTask TickAsync(
        float dt,
        long nowMs,
        IOverlayFrameSink sink,
        CancellationToken cancellationToken)
    {
        BackendSnapshot snapshot = _backend.CurrentSnapshot;
        OverlayUiState uiState = ReconcileState(snapshot);

        // Subscribe to active thread detail when selection changes
        if (!string.IsNullOrWhiteSpace(uiState.SelectedThreadId) &&
            !string.Equals(uiState.SelectedThreadId, _subscribedThreadId, StringComparison.Ordinal))
        {
            _subscribedThreadId = uiState.SelectedThreadId;
            _ = _backend.SubscribeThreadAsync(_subscribedThreadId, cancellationToken);
        }

        while (_pointerQueue.TryDequeue(out PanelPointerInput input))
        {
            uiState = await ProcessPointerAsync(input, uiState, snapshot, cancellationToken);
        }

        _topCardsScroll.Step(dt, autoAnchorBottom: false);
        _feedScroll.Step(dt, autoAnchorBottom: true);

        DateTimeOffset now = DateTimeOffset.UtcNow;

        IReadOnlyList<ThreadSummary> orderedThreads = ThreadOrderingPolicy.OrderForWristBar(snapshot.Threads);
        IReadOnlyList<AnimatedThreadCardSlot> animatedSlots = _cardAnimator.Update(
            orderedThreads,
            PanelMetrics.CardWidth,
            PanelMetrics.CardGap,
            dt);

        float topContentWidth = _topBarRenderer.Render(
            _topSurface.Canvas,
            snapshot,
            uiState,
            _topCardsScroll.Offset,
            _hoveredTopZoneId,
            now,
            nowMs,
            _fonts,
            _topHitZones,
            animatedSlots,
            _topPointerCursor);
        _topCardsScroll.UpdateBounds(topContentWidth, PanelMetrics.CardsViewport.Width, autoAnchorBottom: false);
        sink.SubmitTopBar(_topSurface.GetView(), alpha: 1f);

        DrawerMode drawerMode = uiState.ResolveDrawerMode(snapshot.PendingInputs.Count);
        bool drawerVisible = drawerMode != DrawerMode.Closed;
        if (drawerVisible)
        {
            float feedHeight = _drawerRenderer.Render(
                _drawerSurface.Canvas,
                snapshot,
                uiState,
                _feedScroll.Offset,
                _feedScroll.ShowJumpToBottomButton,
                _hoveredDrawerZoneId,
                now,
                nowMs,
                _fonts,
                _drawerHitZones,
                _drawerPointerCursor);

            if (drawerMode == DrawerMode.Thread)
            {
                _feedScroll.UpdateBounds(feedHeight, PanelMetrics.DrawerFeedViewport.Height, autoAnchorBottom: true);
            }
        }

        sink.SubmitBottomDrawer(_drawerSurface.GetView(), alpha: 1f, visible: drawerVisible);
    }

    private async Task<OverlayUiState> ProcessPointerAsync(
        PanelPointerInput input,
        OverlayUiState uiState,
        BackendSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        if (input.Surface == OverlayPanelSurface.TopBar)
        {
            _topPointerCursor = input.Kind == PointerActionKind.Leave || !input.ShowReticle
                ? PointerCursorState.Hidden
                : new PointerCursorState(true, input.X, input.Y, input.IsPressed);

            switch (input.Kind)
            {
                case PointerActionKind.Leave:
                    _hoveredTopZoneId = null;
                    return uiState;

                case PointerActionKind.Move:
                case PointerActionKind.PressDown:
                    _hoveredTopZoneId = _topHitZones.HitTest(input.X, input.Y)?.ZoneId;
                    return uiState;

                case PointerActionKind.Drag:
                    _topCardsScroll.ApplyDragDelta(-input.DeltaX, autoAnchorBottom: false);
                    return uiState;

                case PointerActionKind.Wheel:
                    _topCardsScroll.ApplyWheelDelta(input.DeltaY, autoAnchorBottom: false);
                    return uiState;

                case PointerActionKind.Click:
                    HitZone? hit = _topHitZones.HitTest(input.X, input.Y);
                    if (hit is not null)
                    {
                        uiState = await _dispatcher.HandleHitAsync(hit, uiState, snapshot, cancellationToken);
                        SetUiState(uiState);
                    }

                    return uiState;
            }

            return uiState;
        }

        _drawerPointerCursor = input.Kind == PointerActionKind.Leave || !input.ShowReticle
            ? PointerCursorState.Hidden
            : new PointerCursorState(true, input.X, input.Y, input.IsPressed);

        switch (input.Kind)
        {
            case PointerActionKind.Leave:
                _hoveredDrawerZoneId = null;
                return uiState;

            case PointerActionKind.Move:
            case PointerActionKind.PressDown:
                _hoveredDrawerZoneId = _drawerHitZones.HitTest(input.X, input.Y)?.ZoneId;
                return uiState;

            case PointerActionKind.Drag:
                _feedScroll.ApplyDragDelta(-input.DeltaY, autoAnchorBottom: true);
                return uiState;

            case PointerActionKind.Wheel:
                _feedScroll.ApplyWheelDelta(input.DeltaY, autoAnchorBottom: true);
                return uiState;

            case PointerActionKind.Click:
                HitZone? hit = _drawerHitZones.HitTest(input.X, input.Y);
                if (hit is not null)
                {
                    uiState = await _dispatcher.HandleHitAsync(hit, uiState, snapshot, cancellationToken);
                    SetUiState(uiState);
                }

                return uiState;

            default:
                return uiState;
        }
    }

    private OverlayUiState ReconcileState(BackendSnapshot snapshot)
    {
        lock (_stateLock)
        {
            _uiState = OverlayStateReducer.ReconcileWithSnapshot(_uiState, snapshot);
            return _uiState;
        }
    }

    private void SetUiState(OverlayUiState state)
    {
        lock (_stateLock)
        {
            _uiState = state;
        }
    }

    private void OnBackendSnapshotChanged(BackendSnapshot snapshot)
    {
        ReconcileState(snapshot);
        SnapshotObserved?.Invoke(snapshot);
    }

    private void OnVoiceStateChanged(VoiceSessionState voiceState)
    {
        lock (_stateLock)
        {
            _uiState = _uiState with { VoiceSession = voiceState };
        }
    }
}
