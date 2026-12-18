namespace VrT3Code.Domain.Spatial;

/// <summary>
/// Inertial 1D scroll physics with live-edge auto-anchoring for streaming thread timelines.
/// </summary>
public sealed class ScrollPhysics
{
    private const float BottomSnapTolerancePx = 28f;
    private const float FrictionPerSecond = 8.5f;

    public float Offset { get; private set; }

    public float Velocity { get; private set; }

    public float MaxOffset { get; private set; }

    public bool IsPinnedToBottom { get; private set; } = true;

    public bool ShowJumpToBottomButton => MaxOffset > 8f && !IsPinnedToBottom;

    public void UpdateBounds(float contentExtent, float viewportExtent, bool autoAnchorBottom)
    {
        float newMax = Math.Max(0f, contentExtent - viewportExtent);
        MaxOffset = newMax;

        if (autoAnchorBottom && IsPinnedToBottom)
        {
            Offset = newMax;
            Velocity = 0f;
            return;
        }

        Offset = Math.Clamp(Offset, 0f, MaxOffset);
        if (autoAnchorBottom && (MaxOffset - Offset) <= BottomSnapTolerancePx)
        {
            IsPinnedToBottom = true;
        }
    }

    public void ApplyDragDelta(float deltaPx, bool autoAnchorBottom)
    {
        Offset = Math.Clamp(Offset + deltaPx, 0f, MaxOffset);
        Velocity = deltaPx * 18f;

        if (autoAnchorBottom)
        {
            IsPinnedToBottom = (MaxOffset - Offset) <= BottomSnapTolerancePx;
        }
    }

    public void ApplyWheelDelta(float deltaPx, bool autoAnchorBottom)
    {
        Offset = Math.Clamp(Offset + deltaPx, 0f, MaxOffset);
        Velocity = 0f;

        if (autoAnchorBottom)
        {
            IsPinnedToBottom = (MaxOffset - Offset) <= BottomSnapTolerancePx;
        }
    }

    public void JumpToBottom()
    {
        Offset = MaxOffset;
        Velocity = 0f;
        IsPinnedToBottom = true;
    }

    public void JumpToTop()
    {
        Offset = 0f;
        Velocity = 0f;
        IsPinnedToBottom = MaxOffset <= BottomSnapTolerancePx;
    }

    public void Step(float deltaSeconds, bool autoAnchorBottom)
    {
        if (Math.Abs(Velocity) < 0.5f)
        {
            Velocity = 0f;
            return;
        }

        float dt = Math.Clamp(deltaSeconds, 0f, 0.1f);
        Offset = Math.Clamp(Offset + (Velocity * dt), 0f, MaxOffset);
        Velocity *= MathF.Exp(-FrictionPerSecond * dt);

        if (Offset <= 0f || Offset >= MaxOffset)
        {
            Velocity = 0f;
        }

        if (autoAnchorBottom && (MaxOffset - Offset) <= BottomSnapTolerancePx)
        {
            IsPinnedToBottom = true;
        }
    }
}
