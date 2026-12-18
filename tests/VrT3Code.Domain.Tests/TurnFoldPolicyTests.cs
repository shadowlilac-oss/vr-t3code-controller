using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using Xunit;

namespace VrT3Code.Domain.Tests;

public sealed class TurnFoldPolicyTests
{
    [Fact]
    public void RunningTurnStaysExpandedByDefaultAndCanBeCollapsedExplicitly()
    {
        var turn = new ThreadTurn("t-run", 0, TurnStatus.Running, DateTimeOffset.UtcNow, null, null, Array.Empty<TurnEntry>());
        var empty = new HashSet<string>(StringComparer.Ordinal);
        var collapsed = new HashSet<string>(StringComparer.Ordinal) { "t-run" };

        Assert.True(TurnFoldPolicy.IsWorkLogExpanded(turn, isLatestTurn: true, empty, empty));
        Assert.False(TurnFoldPolicy.IsWorkLogExpanded(turn, isLatestTurn: true, empty, collapsed));
    }

    [Fact]
    public void SettledTurnAutoFoldsWorkLogUntilExplicitlyExpanded()
    {
        var turn = new ThreadTurn("t-done", 0, TurnStatus.Completed, DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow, null, Array.Empty<TurnEntry>());
        var empty = new HashSet<string>(StringComparer.Ordinal);
        var expanded = new HashSet<string>(StringComparer.Ordinal) { "t-done" };

        Assert.False(TurnFoldPolicy.IsWorkLogExpanded(turn, isLatestTurn: true, empty, empty));
        Assert.True(TurnFoldPolicy.IsWorkLogExpanded(turn, isLatestTurn: true, expanded, empty));
    }
}
