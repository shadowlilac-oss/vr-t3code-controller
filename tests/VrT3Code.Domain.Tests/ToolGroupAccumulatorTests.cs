using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using Xunit;

namespace VrT3Code.Domain.Tests;

public sealed class ToolGroupAccumulatorTests
{
    [Fact]
    public void FormatsNaturalSummaryAndPropagatesErrorFlag()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var steps = new[]
        {
            new ToolStepItem("1", ToolStepKind.Read, ToolStepStatus.Done, "a.cs", null, now, now),
            new ToolStepItem("2", ToolStepKind.Read, ToolStepStatus.Done, "b.cs", null, now, now),
            new ToolStepItem("3", ToolStepKind.Edit, ToolStepStatus.Done, "a.cs", null, now, now),
            new ToolStepItem("4", ToolStepKind.Command, ToolStepStatus.Error, "dotnet test", "1 failed", now, now),
            new ToolStepItem("5", ToolStepKind.Command, ToolStepStatus.Done, "dotnet test", "passed", now, now),
        };

        string label = ToolGroupAccumulator.BuildSummaryLabel(steps);
        Assert.Equal("Read 2 files, changed 1 file, and ran 2 commands", label);
        Assert.True(ToolGroupAccumulator.HasAnyError(steps));
    }
}
