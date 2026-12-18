namespace VrT3Code.Domain.Ports;

public enum OverlayPanelSurface
{
    TopBar = 0,
    BottomDrawer = 1,
}

public enum PointerActionKind
{
    Move = 0,
    PressDown = 1,
    Drag = 2,
    Click = 3,
    DragEnd = 4,
    Wheel = 5,
    Leave = 6,
}

public readonly record struct PanelPointerInput(
    OverlayPanelSurface Surface,
    PointerActionKind Kind,
    float X,
    float Y,
    float DeltaX,
    float DeltaY,
    bool ShowReticle = false,
    bool IsPressed = false);

public sealed record FrameBufferView(
    int Width,
    int Height,
    IntPtr Pixels,
    int RowBytes);

public interface IOverlayFrameSink
{
    void SubmitTopBar(FrameBufferView frame, float alpha);

    void SubmitBottomDrawer(FrameBufferView frame, float alpha, bool visible);
}

public interface IOverlayRuntimeHost : IAsyncDisposable
{
    string ModeName { get; }

    Task RunAsync(
        Func<float, long, IOverlayFrameSink, ValueTask> onTick,
        Action<PanelPointerInput> onPointerInput,
        CancellationToken cancellationToken);
}
