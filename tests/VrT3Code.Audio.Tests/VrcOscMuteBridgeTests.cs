using VrT3Code.Audio.Osc;
using Xunit;

namespace VrT3Code.Audio.Tests;

public sealed class VrcOscMuteBridgeTests
{
    [Fact]
    public async Task GenerationGuardedLeaseNeverUnmutesNewerSessionAndRestoresCleanly()
    {
        int pulseCount = 0;
        await using var bridge = new VrcOscMuteBridge(
            new VrcOscConfig(VrcOscMuteMode.AutoMuteWhileRecording, ListenPort: 0),
            (payload, _) =>
            {
                if (OscPacketCodec.TryDecodeSingle(payload, out OscMessage m) && m.IntValue == 1)
                {
                    Interlocked.Increment(ref pulseCount);
                }

                return Task.CompletedTask;
            });

        // Observe VRChat unmuted
        bridge.ApplyObservedPacket(OscPacketCodec.EncodeBool(VrcOscMuteBridge.VrcMuteSelfParamAddress, false));

        IAsyncDisposable lease1 = await bridge.AcquireMuteLeaseAsync(CancellationToken.None);
        Assert.Equal(1, pulseCount);

        // Second recording starts before lease1 finishes cleanup
        IAsyncDisposable lease2 = await bridge.AcquireMuteLeaseAsync(CancellationToken.None);
        Assert.Equal(1, pulseCount);

        // Stale lease1 release must NOT unmute underneath lease2
        await lease1.DisposeAsync();
        Assert.Equal(1, pulseCount);

        // Active lease2 release restores unmute
        await lease2.DisposeAsync();
        Assert.Equal(2, pulseCount);
    }

    [Fact]
    public async Task RequireAlreadyMutedRejectsWhenVrcMicIsLive()
    {
        await using var bridge = new VrcOscMuteBridge(
            new VrcOscConfig(VrcOscMuteMode.RequireAlreadyMuted, ListenPort: 0),
            (_, _) => Task.CompletedTask);

        bridge.ApplyObservedPacket(OscPacketCodec.EncodeBool(VrcOscMuteBridge.VrcMuteSelfParamAddress, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => bridge.AcquireMuteLeaseAsync(CancellationToken.None));

        bridge.ApplyObservedPacket(OscPacketCodec.EncodeBool(VrcOscMuteBridge.VrcMuteSelfParamAddress, true));
        await using IAsyncDisposable lease = await bridge.AcquireMuteLeaseAsync(CancellationToken.None);
        Assert.NotNull(lease);
    }
}
