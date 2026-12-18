using System.Numerics;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;
using Xunit;

namespace VrT3Code.Domain.Tests;

public sealed class SpatialMathTests
{
    [Fact]
    public void GlanceFadeHysteresisPreventsFlickerBetweenThresholds()
    {
        var model = new GlanceFadeModel(showThreshold: 0.62f, hideThreshold: 0.44f);
        model.Update(0.55f, forceVisible: false, deltaSeconds: 0.1f);
        Assert.False(model.IsTargetVisible);

        model.Update(0.65f, forceVisible: false, deltaSeconds: 0.2f);
        Assert.True(model.IsTargetVisible);

        // Staying inside the deadband keeps visibility locked on
        model.Update(0.50f, forceVisible: false, deltaSeconds: 0.1f);
        Assert.True(model.IsTargetVisible);

        // Dropping below hide threshold fades out
        model.Update(0.40f, forceVisible: false, deltaSeconds: 0.1f);
        Assert.False(model.IsTargetVisible);
    }

    [Fact]
    public void TouchPokeDistinguishesCleanTapFromScrollDrag()
    {
        var poke = new TouchPokeMath(hoverMaxMeters: 0.08f, pressEnterMeters: 0.008f, pressExitMeters: 0.018f, dragDeadzoneUv: 0.025f);

        PokeInteractionEvent down = poke.Update(true, new Vector2(0.5f, 0.5f), 0.004f);
        Assert.Equal(PokeEventKind.PressDown, down.Kind);

        PokeInteractionEvent click = poke.Update(true, new Vector2(0.505f, 0.505f), 0.022f);
        Assert.Equal(PokeEventKind.ClickRelease, click.Kind);

        // Now press and drag past deadzone
        poke.Update(true, new Vector2(0.5f, 0.5f), 0.004f);
        PokeInteractionEvent drag = poke.Update(true, new Vector2(0.5f, 0.62f), 0.004f);
        Assert.Equal(PokeEventKind.DragMove, drag.Kind);

        PokeInteractionEvent dragEnd = poke.Update(true, new Vector2(0.5f, 0.62f), 0.025f);
        Assert.Equal(PokeEventKind.DragRelease, dragEnd.Kind);
    }

    [Fact]
    public void UsagePaceAndDurationFormattingMatchT3CodeStyle()
    {
        DateTimeOffset now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var window = new UsageLimitWindow("5h", "5h", 38.0, null, now + TimeSpan.FromHours(2) + TimeSpan.FromMinutes(30), TimeSpan.FromHours(5));

        UsageBarMetrics metrics = UsagePaceMath.Compute(window, now);
        Assert.Equal("38%", metrics.PercentLabel);
        Assert.Equal("2h 30m", metrics.ResetLabel);
        Assert.NotNull(metrics.PaceFraction);
        Assert.InRange(metrics.PaceFraction!.Value, 0.49f, 0.51f);
        Assert.Equal("2m 05s".Replace("05", "5"), DurationFormatter.FormatElapsed(TimeSpan.FromSeconds(125)));
    }
}
