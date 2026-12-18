using System.Text.Json.Nodes;
using VrT3Code.Protocol.Auth;
using VrT3Code.Protocol.Rpc;
using Xunit;

namespace VrT3Code.Protocol.Tests;

public sealed class EffectRpcFrameCodecTests
{
    [Fact]
    public void BuildsWebSocketUriWithProtocolV2AndTicket()
    {
        var cfg = new T3ConnectionConfig(new Uri("https://t3.example.local:3773"));
        Uri uri = EffectRpcFrameCodec.BuildRpcWebSocketUri(cfg, "tk_abc+123");

        Assert.Equal("wss", uri.Scheme);
        Assert.Contains("orchestrationProtocol=2", uri.Query);
        Assert.Contains("wsTicket=tk_abc%2B123", uri.Query);
    }

    [Fact]
    public void EncodesAndDecodesChunkExitAndPongFrames()
    {
        string req = EffectRpcFrameCodec.EncodeRequest("42", "server.getConfig", new JsonObject());
        Assert.Contains("\"_tag\":\"Request\"", req);
        Assert.Contains("\"id\":\"42\"", req);
        Assert.Contains("\"tag\":\"server.getConfig\"", req);
        Assert.Contains("\"headers\":[]", req);

        EffectRpcServerFrame chunk = EffectRpcFrameCodec.DecodeServerFrame(
            """{"_tag":"Chunk","requestId":"7","values":[{"ok":true},{"count":2}]}""");
        Assert.Equal(EffectRpcServerFrameKind.Chunk, chunk.Kind);
        Assert.Equal("7", chunk.RequestId);
        Assert.Equal(2, chunk.ChunkValues.Count);

        EffectRpcServerFrame exitOk = EffectRpcFrameCodec.DecodeServerFrame(
            """{"_tag":"Exit","requestId":"7","exit":{"_tag":"Success","value":{"done":true}}}""");
        Assert.Equal(EffectRpcServerFrameKind.Exit, exitOk.Kind);
        Assert.True(exitOk.IsSuccessExit);

        EffectRpcServerFrame pong = EffectRpcFrameCodec.DecodeServerFrame("""{"_tag":"Pong"}""");
        Assert.Equal(EffectRpcServerFrameKind.Pong, pong.Kind);
    }
}
