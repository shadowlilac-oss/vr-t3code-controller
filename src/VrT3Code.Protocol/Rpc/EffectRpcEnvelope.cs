using System.Text.Json;

namespace VrT3Code.Protocol.Rpc;

public enum EffectRpcServerFrameKind
{
    Unknown = 0,
    Chunk = 1,
    Exit = 2,
    Pong = 3,
}

public sealed record EffectRpcServerFrame(
    EffectRpcServerFrameKind Kind,
    string? RequestId,
    IReadOnlyList<JsonElement> ChunkValues,
    JsonElement? ExitElement,
    bool IsSuccessExit,
    string? FailureMessage);
