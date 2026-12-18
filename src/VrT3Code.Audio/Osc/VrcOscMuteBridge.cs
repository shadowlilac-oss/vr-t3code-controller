using System.Net.Sockets;
using VrT3Code.Domain.Ports;

namespace VrT3Code.Audio.Osc;

/// <summary>
/// Generation-guarded VRChat OSC mute coordinator.
/// Tracks VRChat's /avatar/parameters/MuteSelf state and guarantees rapid tap/cancel sequences
/// never leave VRChat stuck muted.
/// </summary>
public sealed class VrcOscMuteBridge : IVrcMuteBridge
{
    public const string VrcVoiceToggleAddress = "/input/Voice";
    public const string VrcMuteSelfParamAddress = "/avatar/parameters/MuteSelf";

    private readonly VrcOscConfig _config;
    private readonly Func<byte[], CancellationToken, Task> _sendUdpAsync;
    private readonly UdpClient? _senderClient;
    private readonly UdpClient? _listenerClient;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task? _listenTask;

    private long _generation;
    private volatile bool _isVrcMuted;
    private volatile bool _hasObservedVrcMuteState;
    private bool _weAppliedMute;

    public VrcOscMuteBridge(
        VrcOscConfig config,
        Func<byte[], CancellationToken, Task>? customSender = null)
    {
        _config = config;
        if (customSender is not null)
        {
            _sendUdpAsync = customSender;
            return;
        }

        _senderClient = new UdpClient();
        _sendUdpAsync = async (payload, ct) =>
        {
            await _senderClient.SendAsync(payload, payload.Length, _config.Host, _config.SendPort).WaitAsync(ct);
        };

        if (_config.Mode != VrcOscMuteMode.Off && _config.ListenPort > 0)
        {
            try
            {
                _listenerClient = new UdpClient(_config.ListenPort);
                _listenTask = Task.Run(() => ListenLoopAsync(_listenerClient, _cts.Token), CancellationToken.None);
            }
            catch
            {
                // Another OSC tool may own port 9001; degrade gracefully without failing startup.
                _listenerClient = null;
            }
        }
    }

    public bool IsVrcCurrentlyMuted => _isVrcMuted;

    public void ApplyObservedPacket(ReadOnlySpan<byte> packet)
    {
        if (OscPacketCodec.TryDecodeSingle(packet, out OscMessage msg) &&
            string.Equals(msg.Address, VrcMuteSelfParamAddress, StringComparison.Ordinal) &&
            msg.BoolValue.HasValue)
        {
            _isVrcMuted = msg.BoolValue.Value;
            _hasObservedVrcMuteState = true;
        }
    }

    public async Task<IAsyncDisposable> AcquireMuteLeaseAsync(CancellationToken cancellationToken)
    {
        long leaseGen = Interlocked.Increment(ref _generation);

        if (_config.Mode == VrcOscMuteMode.Off)
        {
            return NoOpLease.Instance;
        }

        if (_config.Mode == VrcOscMuteMode.RequireAlreadyMuted)
        {
            if (_hasObservedVrcMuteState && !_isVrcMuted)
            {
                throw new InvalidOperationException("VRChat microphone is unmuted. Mute VRChat before dictating.");
            }

            return NoOpLease.Instance;
        }

        bool shouldMute = !_hasObservedVrcMuteState || !_isVrcMuted;
        if (shouldMute && !_weAppliedMute)
        {
            await PulseVoiceToggleAsync(cancellationToken);
            _weAppliedMute = true;
        }

        return new GuardedLease(this, leaseGen);
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        if (_weAppliedMute)
        {
            try
            {
                await PulseVoiceToggleAsync(CancellationToken.None);
            }
            catch
            {
                // Best effort unmute on exit.
            }

            _weAppliedMute = false;
        }

        _listenerClient?.Dispose();
        if (_listenTask is not null)
        {
            try { await _listenTask; } catch { }
        }

        _senderClient?.Dispose();
        _cts.Dispose();
    }

    private async ValueTask ReleaseLeaseAsync(long leaseGen)
    {
        if (Volatile.Read(ref _generation) != leaseGen)
        {
            // A newer recording lease superseded this one; do not unmute underneath it.
            return;
        }

        if (_weAppliedMute)
        {
            _weAppliedMute = false;
            try
            {
                await PulseVoiceToggleAsync(CancellationToken.None);
            }
            catch
            {
                // Ignore UDP send errors on release.
            }
        }
    }

    private async Task PulseVoiceToggleAsync(CancellationToken cancellationToken)
    {
        byte[] down = OscPacketCodec.EncodeInt(VrcVoiceToggleAddress, 1);
        byte[] up = OscPacketCodec.EncodeInt(VrcVoiceToggleAddress, 0);
        await _sendUdpAsync(down, cancellationToken);
        await Task.Delay(35, cancellationToken);
        await _sendUdpAsync(up, cancellationToken);
    }

    private async Task ListenLoopAsync(UdpClient client, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                UdpReceiveResult result = await client.ReceiveAsync(cancellationToken);
                ApplyObservedPacket(result.Buffer);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal exit.
        }
        catch (ObjectDisposedException)
        {
            // Normal exit.
        }
        catch
        {
            // Ignore transient socket receive errors.
        }
    }

    private sealed class GuardedLease : IAsyncDisposable
    {
        private readonly VrcOscMuteBridge _owner;
        private readonly long _generation;
        private int _disposed;

        public GuardedLease(VrcOscMuteBridge owner, long generation)
        {
            _owner = owner;
            _generation = generation;
        }

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                return _owner.ReleaseLeaseAsync(_generation);
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class NoOpLease : IAsyncDisposable
    {
        public static NoOpLease Instance { get; } = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
