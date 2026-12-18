using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;
using VrT3Code.Protocol.Demo;
using Xunit;

namespace VrT3Code.Protocol.Tests;

public sealed class DemoT3BackendTests
{
    [Fact]
    public async Task SupportsSteerInterruptAndNewThreadCreation()
    {
        await using var backend = new DemoT3Backend();
        Assert.True(backend.CurrentSnapshot.IsDemoMode);
        Assert.True(backend.CurrentSnapshot.Threads.Count >= 4);

        await backend.DispatchMessageAsync("thr-api", "Check sliding TTL lock", MessageDispatchMode.SteerActive, CancellationToken.None);
        ThreadDetail apiDetail = backend.CurrentSnapshot.ThreadDetails["thr-api"];
        Assert.Contains(apiDetail.Turns[^1].Entries, e => e.Kind == TurnEntryKind.SteeredMessage && e.Text == "Check sliding TTL lock");

        await backend.InterruptRunAsync("thr-api", CancellationToken.None);
        Assert.Equal(ThreadActivityStatus.Stopped, backend.CurrentSnapshot.Threads.First(t => t.ThreadId == "thr-api").Status);
        Assert.Contains(backend.CurrentSnapshot.ThreadDetails["thr-api"].Turns[^1].Entries, e => e.Text == "Run interrupted");

        string? launchedId = await backend.LaunchThreadAsync(
            new LaunchThreadRequest("env-devbox", "proj-wrist", ProviderKind.ClaudeAgent, "Verify curvature clamping"),
            CancellationToken.None);
        Assert.False(string.IsNullOrWhiteSpace(launchedId));
        Assert.Equal(launchedId, backend.CurrentSnapshot.Threads[0].ThreadId);
    }
}
