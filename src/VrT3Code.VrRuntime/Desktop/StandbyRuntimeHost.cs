using VrT3Code.Domain.Ports;
using VrT3Code.VrRuntime.OpenVr;

namespace VrT3Code.VrRuntime.Desktop;

/// <summary>
/// Lightweight standby host used when SteamVR is not running yet and Desktop Preview is closed.
/// Keeps the T3 Code backend connection alive for the Settings window and exits as soon as
/// SteamVR starts so the supervisor can seamlessly attach the OpenVR overlay.
/// </summary>
public sealed class StandbyRuntimeHost : IOverlayRuntimeHost
{
    public string ModeName => "Waiting for SteamVR";

    public async Task RunAsync(
        Func<float, long, IOverlayFrameSink, ValueTask> onTick,
        Action<PanelPointerInput> onPointerInput,
        CancellationToken cancellationToken)
    {
        var nullSink = new NullFrameSink();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        long elapsedMs = 0;

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                elapsedMs += 2000;
                await onTick(0.1f, elapsedMs, nullSink);

                if (OpenVrOverlayHost.TryInitializeOpenVr(out _))
                {
                    Valve.VR.OpenVR.Shutdown();
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Clean shutdown or handoff to Desktop Preview / settings reload.
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class NullFrameSink : IOverlayFrameSink
    {
        public void SubmitTopBar(FrameBufferView frame, float alpha)
        {
        }

        public void SubmitBottomDrawer(FrameBufferView frame, float alpha, bool visible)
        {
        }
    }
}
