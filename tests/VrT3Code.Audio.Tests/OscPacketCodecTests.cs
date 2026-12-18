using VrT3Code.Audio.Osc;
using Xunit;

namespace VrT3Code.Audio.Tests;

public sealed class OscPacketCodecTests
{
    [Fact]
    public void RoundTripsIntAndBoolOscPacketsWithFourByteAlignment()
    {
        byte[] voiceDown = OscPacketCodec.EncodeInt("/input/Voice", 1);
        Assert.Equal(0, voiceDown.Length % 4);
        Assert.True(OscPacketCodec.TryDecodeSingle(voiceDown, out OscMessage decodedVoice));
        Assert.Equal("/input/Voice", decodedVoice.Address);
        Assert.Equal(1, decodedVoice.IntValue);

        byte[] muteTrue = OscPacketCodec.EncodeBool("/avatar/parameters/MuteSelf", true);
        Assert.Equal(0, muteTrue.Length % 4);
        Assert.True(OscPacketCodec.TryDecodeSingle(muteTrue, out OscMessage decodedMute));
        Assert.Equal("/avatar/parameters/MuteSelf", decodedMute.Address);
        Assert.True(decodedMute.BoolValue);
    }
}
