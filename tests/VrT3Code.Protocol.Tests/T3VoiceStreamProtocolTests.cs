using VrT3Code.Protocol.Auth;
using VrT3Code.Protocol.Voice;
using Xunit;

namespace VrT3Code.Protocol.Tests;

public sealed class T3VoiceStreamProtocolTests
{
    [Fact]
    public void EncodesStartPcm16AndDecodesPartialAndFinalVoiceFrames()
    {
        var cfg = new T3ConnectionConfig(new Uri("http://127.0.0.1:3773"));
        Uri uri = T3VoiceStreamProtocol.BuildVoiceWebSocketUri(cfg, "media_123");
        Assert.Equal("ws://127.0.0.1:3773/ws/voice?wsTicket=media_123", uri.ToString());

        string start = T3VoiceStreamProtocol.EncodeStart(16000, partialText: true);
        Assert.Contains("\"audioEncoding\":\"pcm16\"", start);
        Assert.Contains("\"partialText\":true", start);

        VoiceServerMessage ready = T3VoiceStreamProtocol.DecodeServerMessage("""{"type":"ready"}""");
        Assert.Equal(VoiceServerMessageKind.Ready, ready.Kind);

        VoiceServerMessage update = T3VoiceStreamProtocol.DecodeServerMessage(
            """{"type":"update","revision":3,"text":{"committed":"Run tests","tentative":"on build-linux"}}""");
        Assert.Equal(VoiceServerMessageKind.Update, update.Kind);
        Assert.Equal("Run tests on build-linux", update.Update?.FullText);

        VoiceServerMessage finished = T3VoiceStreamProtocol.DecodeServerMessage(
            """{"type":"finished","text":"Run tests on build-linux"}""");
        Assert.Equal(VoiceServerMessageKind.Finished, finished.Kind);
        Assert.Equal("Run tests on build-linux", finished.FinalText);
    }

    [Fact]
    public void EncodesValidMonoPcm16WavHeader()
    {
        byte[] pcm = new byte[320];
        byte[] wav = T3CloudVoiceFallbackClient.EncodeMonoPcm16Wav(pcm, 16000);

        Assert.Equal(44 + pcm.Length, wav.Length);
        Assert.Equal((byte)'R', wav[0]);
        Assert.Equal((byte)'I', wav[1]);
        Assert.Equal((byte)'F', wav[2]);
        Assert.Equal((byte)'F', wav[3]);
        Assert.Equal((byte)'W', wav[8]);
        Assert.Equal((byte)'A', wav[9]);
        Assert.Equal((byte)'V', wav[10]);
        Assert.Equal((byte)'E', wav[11]);
    }
}
