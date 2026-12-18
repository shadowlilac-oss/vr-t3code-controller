using System.Text.Json;
using System.Text.Json.Nodes;
using VrT3Code.Domain.Models;
using VrT3Code.Protocol.Auth;

namespace VrT3Code.Protocol.Voice;

public enum VoiceServerMessageKind
{
    Unknown = 0,
    Ready = 1,
    Update = 2,
    Finished = 3,
    Error = 4,
}

public sealed record VoiceServerMessage(
    VoiceServerMessageKind Kind,
    VoiceTranscriptUpdate? Update,
    string? FinalText,
    string? ErrorMessage);

/// <summary>
/// Encodes and decodes T3 Code's /ws/voice live speech-to-text streaming protocol.
/// </summary>
public static class T3VoiceStreamProtocol
{
    public const int MaxBinaryChunkBytes = 64 * 1024;
    public const int MaxInFlightChunks = 2;

    public static Uri BuildVoiceWebSocketUri(T3ConnectionConfig config, string? mediaTicket)
    {
        string path = string.IsNullOrWhiteSpace(mediaTicket)
            ? "/ws/voice"
            : $"/ws/voice?wsTicket={Uri.EscapeDataString(mediaTicket)}";
        return config.BuildWebSocketUri(path);
    }

    public static string EncodeStart(int sampleRateHz, bool partialText = true)
    {
        var obj = new JsonObject
        {
            ["type"] = "start",
            ["audioEncoding"] = "pcm16",
            ["sampleRate"] = sampleRateHz,
            ["partialText"] = partialText,
            ["options"] = new JsonObject(),
        };

        return obj.ToJsonString();
    }

    public static string EncodeFinish() => """{"type":"finish"}""";

    public static string EncodeCancel() => """{"type":"cancel"}""";

    public static VoiceServerMessage DecodeServerMessage(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new VoiceServerMessage(VoiceServerMessageKind.Unknown, null, null, null);
        }

        string type = root.TryGetProperty("type", out JsonElement typeEl) && typeEl.ValueKind == JsonValueKind.String
            ? typeEl.GetString() ?? string.Empty
            : string.Empty;

        switch (type)
        {
            case "ready":
                return new VoiceServerMessage(VoiceServerMessageKind.Ready, null, null, null);

            case "update":
            {
                int rev = root.TryGetProperty("revision", out JsonElement revEl) && revEl.TryGetInt32(out int r)
                    ? r
                    : 0;
                string committed = string.Empty;
                string tentative = string.Empty;

                if (root.TryGetProperty("text", out JsonElement textEl))
                {
                    if (textEl.ValueKind == JsonValueKind.Object)
                    {
                        committed = ReadString(textEl, "committed") ?? string.Empty;
                        tentative = ReadString(textEl, "tentative") ?? string.Empty;
                    }
                    else if (textEl.ValueKind == JsonValueKind.String)
                    {
                        tentative = textEl.GetString() ?? string.Empty;
                    }
                }

                return new VoiceServerMessage(
                    VoiceServerMessageKind.Update,
                    new VoiceTranscriptUpdate(rev, committed, tentative, IsFinal: false),
                    null,
                    null);
            }

            case "finished":
            {
                string text = ReadString(root, "text") ?? string.Empty;
                return new VoiceServerMessage(
                    VoiceServerMessageKind.Finished,
                    new VoiceTranscriptUpdate(int.MaxValue, text, string.Empty, IsFinal: true),
                    text,
                    null);
            }

            case "error":
            {
                string message = ReadString(root, "message", "error") ?? "T3 Code voice transcription failed.";
                return new VoiceServerMessage(VoiceServerMessageKind.Error, null, null, message);
            }

            default:
                return new VoiceServerMessage(VoiceServerMessageKind.Unknown, null, null, null);
        }
    }

    private static string? ReadString(JsonElement obj, params string[] names)
    {
        foreach (string name in names)
        {
            if (obj.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString();
            }
        }

        return null;
    }
}
