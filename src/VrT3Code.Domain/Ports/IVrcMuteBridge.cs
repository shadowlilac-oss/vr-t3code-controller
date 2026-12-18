namespace VrT3Code.Domain.Ports;

/// <summary>
/// Coordinates VRChat microphone muting over OSC so dictating to T3 Code does not leak into VRChat voice.
/// Uses generation-guarded leases so rapid tap/cancel sequences never leave VRChat stuck muted.
/// </summary>
public interface IVrcMuteBridge : IAsyncDisposable
{
    Task<IAsyncDisposable> AcquireMuteLeaseAsync(CancellationToken cancellationToken);
}
