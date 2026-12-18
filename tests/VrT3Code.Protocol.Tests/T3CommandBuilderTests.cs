using System.Text.Json.Nodes;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;
using VrT3Code.Protocol.Orchestration;
using Xunit;

namespace VrT3Code.Protocol.Tests;

public sealed class T3CommandBuilderTests
{
    [Fact]
    public void BuildsMessageDispatchWithExactV2Fields()
    {
        JsonObject steer = T3CommandBuilder.BuildMessageDispatchCommand(
            "thr-1",
            "Focus on token cache tests",
            MessageDispatchMode.SteerActive,
            commandId: "cmd-1",
            messageId: "msg-1");

        Assert.Equal("message.dispatch", steer["type"]?.GetValue<string>());
        Assert.Equal("cmd-1", steer["commandId"]?.GetValue<string>());
        Assert.Equal("msg-1", steer["messageId"]?.GetValue<string>());
        Assert.Equal("steer", steer["deliveryIntent"]?.GetValue<string>());
        Assert.NotNull(steer["attachments"]);
    }

    [Fact]
    public void BuildsApprovalAndUserInputResponsesMatchingOrchestrationV2()
    {
        JsonObject approval = T3CommandBuilder.BuildApprovalResponseCommand("thr-1", "req-1", ApprovalDecision.AcceptForSession, "cmd-2");
        Assert.Equal("runtime-request.respond", approval["type"]?.GetValue<string>());
        Assert.Equal("acceptForSession", approval["decision"]?.GetValue<string>());

        JsonObject input = T3CommandBuilder.BuildUserInputResponseCommand(
            "thr-2",
            "req-2",
            new Dictionary<string, string> { ["q1"] = "Auto-mute while recording" },
            "cmd-3");
        Assert.Equal("runtime-request.respond", input["type"]?.GetValue<string>());
        Assert.Equal("Auto-mute while recording", input["answers"]?["q1"]?.GetValue<string>());
    }

    [Fact]
    public void BuildsSettleThreadCommandMatchingOrchestrationV2()
    {
        JsonObject settle = T3CommandBuilder.BuildSettleThreadCommand("thr-99", commandId: "cmd-settle-1");
        Assert.Equal("thread.settle", settle["type"]?.GetValue<string>());
        Assert.Equal("cmd-settle-1", settle["commandId"]?.GetValue<string>());
        Assert.Equal("thr-99", settle["threadId"]?.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(settle["settledAt"]?.GetValue<string>()));
    }
}
