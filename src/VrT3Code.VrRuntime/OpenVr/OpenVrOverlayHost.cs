using System.Diagnostics;
using System.Numerics;
using Valve.VR;
using VrT3Code.Domain.Ports;
using VrT3Code.Domain.Spatial;
using VrT3Code.Rendering.Layout;
using VrT3Code.VrRuntime.Graphics;

namespace VrT3Code.VrRuntime.OpenVr;

public sealed record OpenVrHostOptions(
    WristHand Hand = WristHand.Left,
    float WidthMeters = 0.28f,
    float Curvature = 0.18f,
    float ShowDotThreshold = 0.62f,
    float HideDotThreshold = 0.44f);

/// <summary>
/// SteamVR IVROverlay runtime host: manages D3D11 textures, curved wrist Top Bar + Hinged Drawer overlays,
/// glance-to-show hysteresis fade, and opposite-hand fingertip poke/drag interaction.
/// </summary>
public sealed class OpenVrOverlayHost : IOverlayRuntimeHost
{
    private const string TopBarOverlayKey = "vr.t3code.controller.topbar";
    private const string DrawerOverlayKey = "vr.t3code.controller.drawer";

    private readonly OpenVrHostOptions _options;
    private readonly OpenVrPoseTracker _poseTracker = new();
    private readonly GlanceFadeModel _glanceFade;
    private readonly TouchPokeMath _topBarPoke = new();
    private readonly TouchPokeMath _drawerPoke = new();

    private D3D11OverlayDevice? _d3dDevice;
    private D3D11DynamicTexture? _topBarTexture;
    private D3D11DynamicTexture? _drawerTexture;
    private OpenVrOverlayPanel? _topBarPanel;
    private OpenVrOverlayPanel? _drawerPanel;
    private bool _vrInitialized;

    public OpenVrOverlayHost(OpenVrHostOptions options)
    {
        _options = options;
        _glanceFade = new GlanceFadeModel(options.ShowDotThreshold, options.HideDotThreshold);
    }

    public string ModeName => "SteamVR OpenVR Overlay";

    public static bool TryInitializeOpenVr(out string? error)
    {
        EVRInitError initErr = EVRInitError.None;
        Valve.VR.OpenVR.Init(ref initErr, EVRApplicationType.VRApplication_Overlay);
        if (initErr != EVRInitError.None)
        {
            error = Valve.VR.OpenVR.GetStringForHmdError(initErr);
            return false;
        }

        error = null;
        return true;
    }

    public async Task RunAsync(
        Func<float, long, IOverlayFrameSink, ValueTask> onTick,
        Action<PanelPointerInput> onPointerInput,
        CancellationToken cancellationToken)
    {
        if (!TryInitializeOpenVr(out string? initError))
        {
            throw new InvalidOperationException($"SteamVR initialization failed: {initError}");
        }

        _vrInitialized = true;

        float topBarHeightMeters = _options.WidthMeters * ((float)PanelMetrics.TopBarHeight / PanelMetrics.TopBarWidth);
        float notifRegionMeters = _options.WidthMeters * (PanelMetrics.BaseBarTop / PanelMetrics.TopBarWidth);
        float drawerHeightMeters = _options.WidthMeters * ((float)PanelMetrics.DrawerHeight / PanelMetrics.DrawerWidth);

        RigidPose baseAnchorPose = WristPoseMath.ComputeTopBarLocalPose(_options.Hand);
        Vector3 upwardShift = Vector3.Transform(new Vector3(0f, notifRegionMeters * 0.5f, 0f), baseAnchorPose.Rotation);
        RigidPose topLocalPose = baseAnchorPose with { Position = baseAnchorPose.Position + upwardShift };
        RigidPose drawerLocalPose = WristPoseMath.ComputeDrawerLocalPose(topLocalPose, topBarHeightMeters, drawerHeightMeters);

        _d3dDevice = D3D11OverlayDevice.Create();
        _topBarTexture = new D3D11DynamicTexture(_d3dDevice, PanelMetrics.TopBarWidth, PanelMetrics.TopBarHeight);
        _drawerTexture = new D3D11DynamicTexture(_d3dDevice, PanelMetrics.DrawerWidth, PanelMetrics.DrawerHeight);

        _topBarPanel = OpenVrOverlayPanel.Create(TopBarOverlayKey, "T3 Code Wrist Top Bar", _options.WidthMeters, _options.Curvature, sortOrder: 2);
        _drawerPanel = OpenVrOverlayPanel.Create(DrawerOverlayKey, "T3 Code Wrist Drawer", _options.WidthMeters, _options.Curvature, sortOrder: 1);

        var sink = new OpenVrFrameSink(_topBarTexture, _drawerTexture, _topBarPanel, _drawerPanel);
        var stopwatch = Stopwatch.StartNew();
        long prevMs = stopwatch.ElapsedMilliseconds;

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(14));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (PollShouldQuit())
                {
                    break;
                }

                long nowMs = stopwatch.ElapsedMilliseconds;
                float dt = Math.Clamp((nowMs - prevMs) / 1000f, 0.001f, 0.1f);
                prevMs = nowMs;

                TrackedVrFrame frame = _poseTracker.Poll(_options.Hand);
                if (frame.HasAnchorWrist)
                {
                    _topBarPanel.SetTrackedDeviceRelativeTransform(frame.AnchorDeviceIndex, topLocalPose);
                    _drawerPanel.SetTrackedDeviceRelativeTransform(frame.AnchorDeviceIndex, drawerLocalPose);

                    RigidPose topWorld = WristPoseMath.Combine(frame.AnchorWristPose, topLocalPose);
                    RigidPose drawerWorld = WristPoseMath.Combine(frame.AnchorWristPose, drawerLocalPose);

                    float dot = frame.HasHmd ? WristPoseMath.ComputeGlanceDot(frame.HmdPose, topWorld) : 1f;
                    float alpha = _glanceFade.Update(dot, forceVisible: false, dt);
                    sink.GlobalAlpha = alpha;

                    if (alpha > 0.25f && frame.HasPointerHand)
                    {
                        ProcessPointerForSurface(
                            OverlayPanelSurface.TopBar,
                            frame.PointerTipWorldPosition,
                            topWorld,
                            _options.WidthMeters,
                            topBarHeightMeters,
                            PanelMetrics.TopBarWidth,
                            PanelMetrics.TopBarHeight,
                            _topBarPoke,
                            onPointerInput);

                        if (sink.IsDrawerVisible)
                        {
                            ProcessPointerForSurface(
                                OverlayPanelSurface.BottomDrawer,
                                frame.PointerTipWorldPosition,
                                drawerWorld,
                                _options.WidthMeters,
                                drawerHeightMeters,
                                PanelMetrics.DrawerWidth,
                                PanelMetrics.DrawerHeight,
                                _drawerPoke,
                                onPointerInput);
                        }
                    }
                }
                else
                {
                    sink.GlobalAlpha = 0f;
                }

                await onTick(dt, nowMs, sink);
            }
        }
        catch (OperationCanceledException)
        {
            // Clean shutdown.
        }
    }

    public ValueTask DisposeAsync()
    {
        _drawerPanel?.Dispose();
        _topBarPanel?.Dispose();
        _drawerTexture?.Dispose();
        _topBarTexture?.Dispose();
        _d3dDevice?.Dispose();

        if (_vrInitialized)
        {
            Valve.VR.OpenVR.Shutdown();
            _vrInitialized = false;
        }

        return ValueTask.CompletedTask;
    }

    private static void ProcessPointerForSurface(
        OverlayPanelSurface surface,
        Vector3 pointerTipWorld,
        RigidPose panelWorldPose,
        float widthMeters,
        float heightMeters,
        int pixelWidth,
        int pixelHeight,
        TouchPokeMath pokeMath,
        Action<PanelPointerInput> onPointerInput)
    {
        bool inside = WristPoseMath.TryProjectPointOntoPanel(
            pointerTipWorld,
            panelWorldPose,
            widthMeters,
            heightMeters,
            out Vector2 uv,
            out float signedDist);

        PokeInteractionEvent ev = pokeMath.Update(inside, uv, signedDist);
        if (ev.Kind == PokeEventKind.None)
        {
            return;
        }

        PointerActionKind mapped = ev.Kind switch
        {
            PokeEventKind.Hover => PointerActionKind.Move,
            PokeEventKind.PressDown => PointerActionKind.PressDown,
            PokeEventKind.DragMove => PointerActionKind.Drag,
            PokeEventKind.ClickRelease => PointerActionKind.Click,
            PokeEventKind.DragRelease => PointerActionKind.DragEnd,
            PokeEventKind.HoverExit => PointerActionKind.Leave,
            _ => PointerActionKind.Move,
        };

        onPointerInput(new PanelPointerInput(
            surface,
            mapped,
            ev.NormalizedUv.X * pixelWidth,
            ev.NormalizedUv.Y * pixelHeight,
            ev.DeltaUv.X * pixelWidth,
            ev.DeltaUv.Y * pixelHeight));
    }

    private static bool PollShouldQuit()
    {
        CVRSystem? system = Valve.VR.OpenVR.System;
        if (system is null)
        {
            return false;
        }

        var vrEvent = new VREvent_t();
        uint size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<VREvent_t>();
        while (system.PollNextEvent(ref vrEvent, size))
        {
            EVREventType type = (EVREventType)vrEvent.eventType;
            if (type is EVREventType.VREvent_Quit or EVREventType.VREvent_ProcessQuit)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class OpenVrFrameSink : IOverlayFrameSink
    {
        private readonly D3D11DynamicTexture _topTex;
        private readonly D3D11DynamicTexture _drawerTex;
        private readonly OpenVrOverlayPanel _topPanel;
        private readonly OpenVrOverlayPanel _drawerPanel;

        public OpenVrFrameSink(
            D3D11DynamicTexture topTex,
            D3D11DynamicTexture drawerTex,
            OpenVrOverlayPanel topPanel,
            OpenVrOverlayPanel drawerPanel)
        {
            _topTex = topTex;
            _drawerTex = drawerTex;
            _topPanel = topPanel;
            _drawerPanel = drawerPanel;
        }

        public float GlobalAlpha { get; set; }

        public bool IsDrawerVisible { get; private set; }

        public void SubmitTopBar(FrameBufferView frame, float alpha)
        {
            float effective = GlobalAlpha * alpha;
            _topPanel.SetVisibilityAndAlpha(effective > 0.01f, effective);
            if (effective > 0.01f)
            {
                _topTex.Upload(frame);
                _topPanel.SubmitD3D11Texture(_topTex.NativePointer);
            }
        }

        public void SubmitBottomDrawer(FrameBufferView frame, float alpha, bool visible)
        {
            IsDrawerVisible = visible;
            float effective = visible ? GlobalAlpha * alpha : 0f;
            _drawerPanel.SetVisibilityAndAlpha(effective > 0.01f, effective);
            if (effective > 0.01f)
            {
                _drawerTex.Upload(frame);
                _drawerPanel.SubmitD3D11Texture(_drawerTex.NativePointer);
            }
        }
    }
}
