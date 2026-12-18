using System.Text.Json.Nodes;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;

namespace VrT3Code.Protocol.Orchestration;

/// <summary>
/// Builds exact T3 Code Orchestration v2 RPC command and subscription payloads.
/// </summary>
public static class T3CommandBuilder
{
    public const string MethodServerGetConfig = "server.getConfig";
    public const string MethodSubscribeServerConfig = "subscribeServerConfig";
    public const string MethodSubscribeShell = "orchestration.subscribeShell";
    public const string MethodSubscribeThread = "orchestration.subscribeThread";
    public const string MethodDispatchCommand = "orchestration.dispatchCommand";
    public const string MethodLaunchThread = "orchestration.launchThread";
    public const string MethodForceStopThread = "orchestration.forceStopThread";

    public static JsonObject BuildSubscribeServerConfigPayload() => new()
    {
        ["omitKeybindings"] = true,
    };

    public static JsonObject BuildSubscribeShellPayload() => new();

    public static JsonObject BuildSubscribeThreadPayload(string threadId) => new()
    {
        ["threadId"] = threadId,
    };

    public static JsonObject BuildMessageDispatchCommand(
        string threadId,
        string text,
        MessageDispatchMode dispatchMode,
        string? commandId = null,
        string? messageId = null,
        DateTimeOffset? createdAt = null)
    {
        var cmd = new JsonObject
        {
            ["type"] = "message.dispatch",
            ["commandId"] = commandId ?? NewId("cmd"),
            ["threadId"] = threadId,
            ["messageId"] = messageId ?? NewId("msg"),
            ["text"] = text,
            ["attachments"] = new JsonArray(),
            ["createdAt"] = (createdAt ?? DateTimeOffset.UtcNow).ToString("O"),
        };

        switch (dispatchMode)
        {
            case MessageDispatchMode.SteerActive:
                cmd["deliveryIntent"] = "steer";
                break;
            case MessageDispatchMode.QueueAfterActive:
                cmd["deliveryIntent"] = "auto";
                cmd["explicitQueue"] = true;
                break;
            default:
                cmd["deliveryIntent"] = "auto";
                break;
        }

        return cmd;
    }

    public static JsonObject BuildRunInterruptCommand(
        string threadId,
        string runId,
        string? reason = null,
        string? commandId = null)
    {
        var cmd = new JsonObject
        {
            ["type"] = "run.interrupt",
            ["commandId"] = commandId ?? NewId("cmd"),
            ["threadId"] = threadId,
            ["runId"] = runId,
        };

        if (!string.IsNullOrWhiteSpace(reason))
        {
            cmd["reason"] = reason;
        }

        return cmd;
    }

    public static JsonObject BuildForceStopThreadPayload(string threadId) => new()
    {
        ["threadId"] = threadId,
    };

    public static JsonObject BuildSettleThreadCommand(
        string threadId,
        string? commandId = null,
        DateTimeOffset? settledAt = null)
    {
        return new JsonObject
        {
            ["type"] = "thread.settle",
            ["commandId"] = commandId ?? NewId("cmd"),
            ["threadId"] = threadId,
            ["settledAt"] = (settledAt ?? DateTimeOffset.UtcNow).ToString("O"),
        };
    }

    public static JsonObject BuildApprovalResponseCommand(
        string threadId,
        string requestId,
        ApprovalDecision decision,
        string? commandId = null)
    {
        string decisionWire = decision switch
        {
            ApprovalDecision.Accept => "accept",
            ApprovalDecision.AcceptForSession => "acceptForSession",
            ApprovalDecision.Decline => "decline",
            ApprovalDecision.Cancel => "cancel",
            _ => "decline",
        };

        return new JsonObject
        {
            ["type"] = "runtime-request.respond",
            ["commandId"] = commandId ?? NewId("cmd"),
            ["threadId"] = threadId,
            ["requestId"] = requestId,
            ["decision"] = decisionWire,
        };
    }

    public static JsonObject BuildUserInputResponseCommand(
        string threadId,
        string requestId,
        IReadOnlyDictionary<string, string> answers,
        string? commandId = null)
    {
        var answersObj = new JsonObject();
        foreach (KeyValuePair<string, string> kv in answers)
        {
            answersObj[kv.Key] = kv.Value;
        }

        return new JsonObject
        {
            ["type"] = "runtime-request.respond",
            ["commandId"] = commandId ?? NewId("cmd"),
            ["threadId"] = threadId,
            ["requestId"] = requestId,
            ["answers"] = answersObj,
        };
    }

    public static JsonObject BuildLaunchThreadPayload(LaunchThreadRequest request, string? defaultModel = null)
    {
        var payload = new JsonObject
        {
            ["projectId"] = request.ProjectId,
            ["environmentId"] = request.EnvironmentId,
            ["message"] = request.Prompt,
            ["title"] = BuildSeedTitle(request.Prompt),
        };

        if (request.Provider != ProviderKind.Unknown)
        {
            var modelSel = new JsonObject
            {
                ["provider"] = ProviderKindParser.ToProtocolId(request.Provider),
            };

            if (!string.IsNullOrWhiteSpace(defaultModel))
            {
                modelSel["model"] = defaultModel;
            }

            payload["modelSelection"] = modelSel;
        }

        return payload;
    }

    private static string BuildSeedTitle(string prompt)
    {
        string trimmed = prompt.Trim();
        if (trimmed.Length <= 52)
        {
            return trimmed;
        }

        return trimmed[..49].TrimEnd() + "...";
    }

    private static string NewId(string prefix) => $"{prefix}_{Guid.NewGuid():N}";
}
