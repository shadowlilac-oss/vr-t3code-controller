using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using Xunit;

namespace VrT3Code.Domain.Tests;

public sealed class PendingInputQueueTests
{
    [Fact]
    public void PreservesStrictFifoArrivalOrderAcrossReplacements()
    {
        var queue = new PendingInputQueue();
        DateTimeOffset t0 = DateTimeOffset.UtcNow;

        PendingInputItem first = MakeApproval("req-b", t0);
        PendingInputItem second = MakeApproval("req-a", t0.AddSeconds(1));

        queue.EnqueueOrUpdate(first);
        queue.EnqueueOrUpdate(second);

        // Even if server returns them reversed in a fresh snapshot, arrival order must remain req-b then req-a.
        queue.ReplaceAllPreservingArrivalOrder(new[]
        {
            second with { ApprovalTitle = "Updated second" },
            first with { ApprovalTitle = "Updated first" },
        });

        IReadOnlyList<PendingInputItem> snap = queue.Snapshot();
        Assert.Equal(2, snap.Count);
        Assert.Equal("req-b", snap[0].RequestId);
        Assert.Equal("Updated first", snap[0].ApprovalTitle);
        Assert.Equal("req-a", snap[1].RequestId);
        Assert.Equal("Updated second", snap[1].ApprovalTitle);
    }

    [Fact]
    public void RemoveDropsCompletedItemAndPromotesNextInQueue()
    {
        var queue = new PendingInputQueue();
        DateTimeOffset now = DateTimeOffset.UtcNow;

        queue.EnqueueOrUpdate(MakeApproval("req-1", now));
        queue.EnqueueOrUpdate(MakeApproval("req-2", now.AddSeconds(2)));

        Assert.True(queue.Remove("req-1"));
        Assert.Equal(1, queue.Count);
        Assert.Equal("req-2", queue.PeekAt(0)?.RequestId);
    }

    private static PendingInputItem MakeApproval(string id, DateTimeOffset createdAt) => new(
        RequestId: id,
        ArrivalSequence: 0,
        Kind: PendingRequestKind.Approval,
        ThreadId: "thr-1",
        ThreadTitle: "Test thread",
        ProjectName: "api-server",
        ProjectMonogram: "AS",
        ProjectAccentHex: "#8b5cf6",
        EnvironmentName: "build-linux",
        Provider: ProviderKind.Antigravity,
        CreatedAt: createdAt,
        ApprovalTitle: "Run command");
}
