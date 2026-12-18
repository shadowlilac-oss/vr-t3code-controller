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
    float HideDotThreshold = 0.44f,
    float Opacity = 0.95f);

/// <summary>
/// SteamVR IVROverlay runtime host: manages D3D11 textures, curved wrist Top Bar + Hinged Drawer overlays,
/// configurable user opacity, glance-to-show hysteresis fade, and a glance-gated second-controller
/// laser pointer + direct fingertip poke interaction.
/// </summary>
public sealed class OpenVrOverlayHost : IOverlayRuntimeHost
{
    private const string TopBarOverlayKey = "vr.t3code.controller.topbar";
    private const string DrawerOverlayKey = "vr.t3code.controller.drawer";
    private const float MaxRayDistanceMeters = 0.85f;
    private const float GuideBeamLengthMeters = 0.18f;

    private readonly OpenVrHostOptions _options;
    private readonly OpenVrPoseTracker _poseTracker = new();
    private readonly GlanceFadeModel _glanceFade;
    private readonly TouchPokeMath _topBarPoke = new();
    private readonly TouchPokeMath _drawerPoke = new();
    private readonly RayPointerMath _topBarRay = new();
    private readonly RayPointerMath _drawerRay = new();

    private D3D11OverlayDevice? _d3dDevice;
    private D3D11DynamicTexture? _topBarTexture;
    private D3D11DynamicTexture? _drawerTexture;
    private OpenVrOverlayPanel? _topBarPanel;
    private OpenVrOverlayPanel? _drawerPanel;
    private OpenVrLaserPointer? _laserPointer;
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
        _laserPointer = OpenVrLaserPointer.Create(_d3dDevice);

        float userOpacity = Math.Clamp(_options.Opacity, 0.25f, 1f);
        var sink = new OpenVrFrameSink(_topBarTexture, _drawerTexture, _topBarPanel, _drawerPanel, userOpacity);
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

                    RigidPose baseWorld = WristPoseMath.Combine(frame.AnchorWristPose, baseAnchorPose);
                    RigidPose topWorld = WristPoseMath.Combine(frame.AnchorWristPose, topLocalPose);
                    RigidPose drawerWorld = WristPoseMath.Combine(frame.AnchorWristPose, drawerLocalPose);

                    float dot = frame.HasHmd ? WristPoseMath.ComputeGlanceDot(frame.HmdPose, baseWorld) : 1f;
                    float alpha = _glanceFade.Update(dot, forceVisible: false, dt);
                    sink.GlobalAlpha = alpha;

                    if (alpha > 0.25f && frame.HasPointerHand)
                    {
                        UpdateSecondControllerPointer(
                            frame,
                            baseWorld.Position,
                            topWorld,
                            drawerWorld,
                            topBarHeightMeters,
                            drawerHeightMeters,
                            sink.IsDrawerVisible,
                            alpha * userOpacity,
                            onPointerInput);
                    }
                    else
                    {
                        HidePointerAndClearHover(onPointerInput);
                    }
                }
                else
                {
                    sink.GlobalAlpha = 0f;
                    HidePointerAndClearHover(onPointerInput);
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
        _laserPointer?.Dispose();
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

    private void UpdateSecondControllerPointer(
        TrackedVrFrame frame,
        Vector3 wristCenterWorld,
        RigidPose topWorld,
        RigidPose drawerWorld,
        float topBarHeightMeters,
        float drawerHeightMeters,
        bool drawerVisible,
        float effectiveOpacity,
        Action<PanelPointerInput> onPointerInput)
    {
        // 1. Direct close fingertip poke (<= 8cm from either panel)
        bool topPokeInside = WristPoseMath.TryProjectPointOntoPanel(
            frame.PointerTipWorldPosition,
            topWorld,
            _options.WidthMeters,
            topBarHeightMeters,
            out Vector2 topPokeUv,
            out float topPokeDist);
        bool topPokeActive = topPokeInside && topPokeDist <= 0.08f && topPokeDist >= -0.05f;

        Vector2 drawerPokeUv = Vector2.Zero;
        float drawerPokeDist = 1f;
        bool drawerPokeInside = drawerVisible && WristPoseMath.TryProjectPointOntoPanel(
            frame.PointerTipWorldPosition,
            drawerWorld,
            _options.WidthMeters,
            drawerHeightMeters,
            out drawerPokeUv,
            out drawerPokeDist);
        bool drawerPokeActive = drawerPokeInside && drawerPokeDist <= 0.08f && drawerPokeDist >= -0.05f;

        if (topPokeActive || drawerPokeActive)
        {
            // Close poke: hide laser beam and drive tactile poke + on-surface reticle
            _laserPointer?.Hide();
            EmitIfEvent(OverlayPanelSurface.TopBar, _topBarRay.Update(false, Vector2.Zero, 0f), PanelMetrics.TopBarWidth, PanelMetrics.TopBarHeight, false, onPointerInput);
            EmitIfEvent(OverlayPanelSurface.BottomDrawer, _drawerRay.Update(false, Vector2.Zero, 0f), PanelMetrics.DrawerWidth, PanelMetrics.DrawerHeight, false, onPointerInput);

            EmitIfEvent(
                OverlayPanelSurface.TopBar,
                _topBarPoke.Update(topPokeActive, topPokeUv, topPokeDist),
                PanelMetrics.TopBarWidth,
                PanelMetrics.TopBarHeight,
                _topBarPoke.IsPressed,
                onPointerInput);
            EmitIfEvent(
                OverlayPanelSurface.BottomDrawer,
                _drawerPoke.Update(drawerPokeActive, drawerPokeUv, drawerPokeDist),
                PanelMetrics.DrawerWidth,
                PanelMetrics.DrawerHeight,
                _drawerPoke.IsPressed,
                onPointerInput);
            return;
        }

        // Clear poke state if switching out to raycast
        EmitIfEvent(OverlayPanelSurface.TopBar, _topBarPoke.Update(false, Vector2.Zero, 1f), PanelMetrics.TopBarWidth, PanelMetrics.TopBarHeight, false, onPointerInput);
        EmitIfEvent(OverlayPanelSurface.BottomDrawer, _drawerPoke.Update(false, Vector2.Zero, 1f), PanelMetrics.DrawerWidth, PanelMetrics.DrawerHeight, false, onPointerInput);

        // 2. Second-controller laser raycast (strictly while glancing at the wrist)
        bool hitTop = WristPoseMath.TryIntersectRayWithPanel(
            frame.PointerTipWorldPosition,
            frame.PointerForwardWorldDirection,
            topWorld,
            _options.WidthMeters,
            topBarHeightMeters,
            MaxRayDistanceMeters,
            out Vector2 topRayUv,
            out Vector3 topHitWorld,
            out float topHitDist);

        Vector2 drawerRayUv = Vector2.Zero;
        Vector3 drawerHitWorld = Vector3.Zero;
        float drawerHitDist = float.MaxValue;
        bool hitDrawer = drawerVisible && WristPoseMath.TryIntersectRayWithPanel(
            frame.PointerTipWorldPosition,
            frame.PointerForwardWorldDirection,
            drawerWorld,
            _options.WidthMeters,
            drawerHeightMeters,
            MaxRayDistanceMeters,
            out drawerRayUv,
            out drawerHitWorld,
            out drawerHitDist);

        if (hitTop && hitDrawer)
        {
            if (topHitDist <= drawerHitDist)
            {
                hitDrawer = false;
            }
            else
            {
                hitTop = false;
            }
        }

        EmitIfEvent(
            OverlayPanelSurface.TopBar,
            _topBarRay.Update(hitTop, topRayUv, frame.PointerTriggerValue),
            PanelMetrics.TopBarWidth,
            PanelMetrics.TopBarHeight,
            _topBarRay.IsPressed,
            onPointerInput);
        EmitIfEvent(
            OverlayPanelSurface.BottomDrawer,
            _drawerRay.Update(hitDrawer, drawerRayUv, frame.PointerTriggerValue),
            PanelMetrics.DrawerWidth,
            PanelMetrics.DrawerHeight,
            _drawerRay.IsPressed,
            onPointerInput);

        Vector3 hmdPos = frame.HasHmd ? frame.HmdPose.Position : wristCenterWorld + new Vector3(0f, 0.35f, 0.35f);
        if (hitTop)
        {
            _laserPointer?.Update(true, frame.PointerTipWorldPosition, topHitWorld, hmdPos, effectiveOpacity * 0.85f);
            return;
        }

        if (hitDrawer)
        {
            _laserPointer?.Update(true, frame.PointerTipWorldPosition, drawerHitWorld, hmdPos, effectiveOpacity * 0.85f);
            return;
        }

        // Subtle short aiming guide ONLY while glancing AND second controller is aimed toward the wrist
        Vector3 toWrist = wristCenterWorld - frame.PointerTipWorldPosition;
        float distToWrist = toWrist.Length();
        if (distToWrist > 0.05f && distToWrist <= MaxRayDistanceMeters)
        {
            float aimDot = Vector3.Dot(frame.PointerForwardWorldDirection, toWrist / distToWrist);
            if (aimDot >= 0.70f)
            {
                float guideLen = Math.Min(GuideBeamLengthMeters, distToWrist * 0.85f);
                Vector3 guideEnd = frame.PointerTipWorldPosition + (frame.PointerForwardWorldDirection * guideLen);
                _laserPointer?.Update(true, frame.PointerTipWorldPosition, guideEnd, hmdPos, effectiveOpacity * 0.45f);
                return;
            }
        }

        _laserPointer?.Hide();
    }

    private void HidePointerAndClearHover(Action<PanelPointerInput> onPointerInput)
    {
        _laserPointer?.Hide();

        if (_topBarPoke.IsHovering || _topBarRay.IsHovering)
        {
            _topBarPoke.Reset();
            _topBarRay.Reset();
            onPointerInput(new PanelPointerInput(OverlayPanelSurface.TopBar, PointerActionKind.Leave, 0f, 0f, 0f, 0f, ShowReticle: false));
        }

        if (_drawerPoke.IsHovering || _drawerRay.IsHovering)
        {
            _drawerPoke.Reset();
            _drawerRay.Reset();
            onPointerInput(new PanelPointerInput(OverlayPanelSurface.BottomDrawer, PointerActionKind.Leave, 0f, 0f, 0f, 0f, ShowReticle: false));
        }
    }

    private static void EmitIfEvent(
        OverlayPanelSurface surface,
        PokeInteractionEvent ev,
        int pixelWidth,
        int pixelHeight,
        bool isPressed,
        Action<PanelPointerInput> onPointerInput)
    {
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

        bool showReticle = mapped != PointerActionKind.Leave;
        onPointerInput(new PanelPointerInput(
            surface,
            mapped,
            ev.NormalizedUv.X * pixelWidth,
            ev.NormalizedUv.Y * pixelHeight,
            ev.DeltaUv.X * pixelWidth,
            ev.DeltaUv.Y * pixelHeight,
            ShowReticle: showReticle,
            IsPressed: isPressed));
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
        private readonly float _userOpacity;

        public OpenVrFrameSink(
            D3D11DynamicTexture topTex,
            D3D11DynamicTexture drawerTex,
            OpenVrOverlayPanel topPanel,
            OpenVrOverlayPanel drawerPanel,
            float userOpacity)
        {
            _topTex = topTex;
            _drawerTex = drawerTex;
            _topPanel = topPanel;
            _drawerPanel = drawerPanel;
            _userOpacity = userOpacity;
        }

        public float GlobalAlpha { get; set; }

        public bool IsDrawerVisible { get; private set; }

        public void SubmitTopBar(FrameBufferView frame, float alpha)
        {
            float effective = GlobalAlpha * _userOpacity * alpha;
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
            float effective = visible ? GlobalAlpha * _userOpacity * alpha : 0f;
            _drawerPanel.SetVisibilityAndAlpha(effective > 0.01f, effective);
            if (effective > 0.01f)
            {
                _drawerTex.Upload(frame);
                _drawerPanel.SubmitD3D11Texture(_drawerTex.NativePointer);
            }
        }
    }
}
