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

    [Fact]
    public void ThreadCardAnimatorSmoothlyGlidesDoneCardToBackInsteadOfTeleporting()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ThreadSummary Make(string id, ThreadActivityStatus status) => new(
            id, "e1", "dev-box", "p1", "web-client", "WC", "#f97316", id,
            ProviderKind.Codex, "gpt-5-codex", status, null, now, 0, false);

        var animator = new ThreadCardAnimator();
        var t1 = Make("t1", ThreadActivityStatus.Working);
        var t2 = Make("t2", ThreadActivityStatus.Working);
        var t3 = Make("t3", ThreadActivityStatus.Working);

        // Initial layout places t1 at x = 0
        IReadOnlyList<AnimatedThreadCardSlot> initial = animator.Update(new[] { t1, t2, t3 }, cardWidth: 400f, cardGap: 14f, deltaSeconds: 0.016f);
        Assert.Equal(0f, initial[0].VisualX);

        // Reorder with t1 now at the back (index 2, targetX = 828)
        IReadOnlyList<AnimatedThreadCardSlot> frame1 = animator.Update(new[] { t2, t3, t1 }, cardWidth: 400f, cardGap: 14f, deltaSeconds: 0.016f);
        AnimatedThreadCardSlot movingDone = Assert.Single(frame1, s => s.Thread.ThreadId == "t1");
        Assert.Equal(828f, movingDone.TargetX);
        Assert.True(movingDone.VisualX > 10f && movingDone.VisualX < 700f, $"Expected smooth intermediate X, got {movingDone.VisualX}");
        Assert.True(animator.HasActiveMotion(frame1));

        // After 1 second of 60fps steps, card settles cleanly onto its target slot
        IReadOnlyList<AnimatedThreadCardSlot> finalSlots = frame1;
        for (int i = 0; i < 65; i++)
        {
            finalSlots = animator.Update(new[] { t2, t3, t1 }, cardWidth: 400f, cardGap: 14f, deltaSeconds: 0.016f);
        }

        AnimatedThreadCardSlot settledSlot = Assert.Single(finalSlots, s => s.Thread.ThreadId == "t1");
        Assert.Equal(828f, settledSlot.VisualX);
        Assert.False(animator.HasActiveMotion(finalSlots));
    }

    [Fact]
    public void ControllerRayIntersectsPanelFrontFaceAndTriggerStateMachineSeparatesClickFromDrag()
    {
        var panelPose = new RigidPose(new Vector3(0f, 0f, 0f), Quaternion.Identity);

        // Ray straight into panel center from 0.30m in front (+Z heading -Z)
        bool hit = WristPoseMath.TryIntersectRayWithPanel(
            new Vector3(0f, 0f, 0.30f),
            new Vector3(0f, 0f, -1f),
            panelPose,
            panelWidthMeters: 0.28f,
            panelHeightMeters: 0.14f,
            maxDistanceMeters: 0.85f,
            out Vector2 uv,
            out Vector3 hitWorld,
            out float dist);

        Assert.True(hit);
        Assert.InRange(uv.X, 0.49f, 0.51f);
        Assert.InRange(uv.Y, 0.49f, 0.51f);
        Assert.InRange(dist, 0.29f, 0.31f);
        Assert.InRange(hitWorld.Z, -0.001f, 0.001f);

        // Ray pointing away from panel must miss
        Assert.False(WristPoseMath.TryIntersectRayWithPanel(
            new Vector3(0f, 0f, 0.30f),
            new Vector3(0f, 0f, 1f),
            panelPose,
            0.28f,
            0.14f,
            0.85f,
            out _,
            out _,
            out _));

        // Ray trigger click vs drag
        var rayMath = new RayPointerMath();
        Assert.Equal(PokeEventKind.Hover, rayMath.Update(true, new Vector2(0.5f, 0.5f), 0.1f).Kind);
        Assert.Equal(PokeEventKind.PressDown, rayMath.Update(true, new Vector2(0.5f, 0.5f), 0.7f).Kind);
        Assert.Equal(PokeEventKind.ClickRelease, rayMath.Update(true, new Vector2(0.502f, 0.502f), 0.2f).Kind);

        rayMath.Update(true, new Vector2(0.5f, 0.5f), 0.7f);
        Assert.Equal(PokeEventKind.DragMove, rayMath.Update(true, new Vector2(0.5f, 0.62f), 0.7f).Kind);
        Assert.Equal(PokeEventKind.DragRelease, rayMath.Update(true, new Vector2(0.5f, 0.62f), 0.1f).Kind);
        Assert.Equal(PokeEventKind.HoverExit, rayMath.Update(false, Vector2.Zero, 0f).Kind);
    }
}
