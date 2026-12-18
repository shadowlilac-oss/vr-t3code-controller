using System.Text.Json;
using System.Text.Json.Nodes;
using VrT3Code.Protocol.Auth;

namespace VrT3Code.Protocol.Rpc;

/// <summary>
/// Encodes and decodes Effect RPC JSON frames (RpcSerialization.layerJson) used by T3 Code's /ws endpoint.
/// </summary>
public static class EffectRpcFrameCodec
{
    public static Uri BuildRpcWebSocketUri(T3ConnectionConfig config, string? wsTicket)
    {
        var queryParts = new List<string>
        {
            $"orchestrationProtocol={config.OrchestrationProtocolVersion}",
        };

        if (!string.IsNullOrWhiteSpace(wsTicket))
        {
            queryParts.Add($"wsTicket={Uri.EscapeDataString(wsTicket)}");
        }

        return config.BuildWebSocketUri("/ws?" + string.Join("&", queryParts));
    }

    public static string EncodeRequest(string requestId, string methodTag, JsonNode? payload)
    {
        var obj = new JsonObject
        {
            ["_tag"] = "Request",
            ["id"] = requestId,
            ["tag"] = methodTag,
            ["payload"] = payload ?? new JsonObject(),
            ["headers"] = new JsonArray(),
        };

        return obj.ToJsonString();
    }

    public static string EncodeAck(string requestId)
    {
        var obj = new JsonObject
        {
            ["_tag"] = "Ack",
            ["requestId"] = requestId,
        };

        return obj.ToJsonString();
    }

    public static string EncodeInterrupt(string requestId)
    {
        var obj = new JsonObject
        {
            ["_tag"] = "Interrupt",
            ["requestId"] = requestId,
            ["interruptors"] = new JsonArray(),
        };

        return obj.ToJsonString();
    }

    public static string EncodePing() => """{"_tag":"Ping"}""";

    public static EffectRpcServerFrame DecodeServerFrame(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement.Clone();

        string? tag = root.ValueKind == JsonValueKind.Object &&
                      root.TryGetProperty("_tag", out JsonElement tagEl) &&
                      tagEl.ValueKind == JsonValueKind.String
            ? tagEl.GetString()
            : null;

        string? requestId = ExtractRequestId(root);

        if (string.Equals(tag, "Pong", StringComparison.Ordinal))
        {
            return new EffectRpcServerFrame(
                EffectRpcServerFrameKind.Pong,
                null,
                Array.Empty<JsonElement>(),
                null,
                true,
                null);
        }

        if (string.Equals(tag, "Chunk", StringComparison.Ordinal))
        {
            var values = new List<JsonElement>();
            if (root.TryGetProperty("values", out JsonElement valuesEl) &&
                valuesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in valuesEl.EnumerateArray())
                {
                    values.Add(item.Clone());
                }
            }

            return new EffectRpcServerFrame(
                EffectRpcServerFrameKind.Chunk,
                requestId,
                values,
                null,
                true,
                null);
        }

        if (string.Equals(tag, "Exit", StringComparison.Ordinal))
        {
            JsonElement? exitEl = root.TryGetProperty("exit", out JsonElement foundExit)
                ? foundExit.Clone()
                : null;

            bool isSuccess = false;
            string? failureMessage = null;
            if (exitEl.HasValue && exitEl.Value.ValueKind == JsonValueKind.Object)
            {
                if (exitEl.Value.TryGetProperty("_tag", out JsonElement exitTag) &&
                    string.Equals(exitTag.GetString(), "Success", StringComparison.Ordinal))
                {
                    isSuccess = true;
                }
                else
                {
                    failureMessage = ExtractFailureMessage(exitEl.Value);
                }
            }

            return new EffectRpcServerFrame(
                EffectRpcServerFrameKind.Exit,
                requestId,
                Array.Empty<JsonElement>(),
                exitEl,
                isSuccess,
                failureMessage);
        }

        return new EffectRpcServerFrame(
            EffectRpcServerFrameKind.Unknown,
            requestId,
            Array.Empty<JsonElement>(),
            null,
            false,
            null);
    }

    private static string? ExtractRequestId(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (root.TryGetProperty("requestId", out JsonElement reqId))
        {
            return reqId.ValueKind == JsonValueKind.String ? reqId.GetString() : reqId.ToString();
        }

        if (root.TryGetProperty("id", out JsonElement id))
        {
            return id.ValueKind == JsonValueKind.String ? id.GetString() : id.ToString();
        }

        return null;
    }

    private static string ExtractFailureMessage(JsonElement exitElement)
    {
        if (exitElement.TryGetProperty("cause", out JsonElement cause) && cause.ValueKind == JsonValueKind.Object)
        {
            if (cause.TryGetProperty("error", out JsonElement err) &&
                err.ValueKind == JsonValueKind.Object &&
                err.TryGetProperty("message", out JsonElement msg) &&
                msg.ValueKind == JsonValueKind.String)
            {
                return msg.GetString() ?? "RPC failed";
            }

            if (cause.TryGetProperty("defect", out JsonElement defect))
            {
                return defect.ToString();
            }
        }

        return exitElement.ToString();
    }
}
