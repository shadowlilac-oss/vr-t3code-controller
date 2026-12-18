namespace VrT3Code.Domain.Spatial;

/// <summary>
/// Asymmetric hysteresis glance visibility controller with smooth alpha damping.
/// Prevents flicker when the user's wrist sits near the gaze threshold.
/// </summary>
public sealed class GlanceFadeModel
{
    private readonly float _showThreshold;
    private readonly float _hideThreshold;
    private readonly float _fadeInRatePerSecond;
    private readonly float _fadeOutRatePerSecond;

    public GlanceFadeModel(
        float showThreshold = 0.62f,
        float hideThreshold = 0.44f,
        float fadeInRatePerSecond = 8.0f,
        float fadeOutRatePerSecond = 5.0f)
    {
        if (hideThreshold > showThreshold)
        {
            throw new ArgumentException("Hide threshold must be <= show threshold.", nameof(hideThreshold));
        }

        _showThreshold = showThreshold;
        _hideThreshold = hideThreshold;
        _fadeInRatePerSecond = fadeInRatePerSecond;
        _fadeOutRatePerSecond = fadeOutRatePerSecond;
    }

    public bool IsTargetVisible { get; private set; }

    public float CurrentAlpha { get; private set; }

    public float Update(float gazeDot, bool forceVisible, float deltaSeconds)
    {
        if (forceVisible)
        {
            IsTargetVisible = true;
        }
        else if (!IsTargetVisible && gazeDot >= _showThreshold)
        {
            IsTargetVisible = true;
        }
        else if (IsTargetVisible && gazeDot <= _hideThreshold)
        {
            IsTargetVisible = false;
        }

        float dt = Math.Clamp(deltaSeconds, 0f, 0.25f);
        float target = IsTargetVisible ? 1f : 0f;
        float rate = IsTargetVisible ? _fadeInRatePerSecond : _fadeOutRatePerSecond;
        float step = rate * dt;

        if (CurrentAlpha < target)
        {
            CurrentAlpha = Math.Min(target, CurrentAlpha + step);
        }
        else if (CurrentAlpha > target)
        {
            CurrentAlpha = Math.Max(target, CurrentAlpha - step);
        }

        return CurrentAlpha;
    }

    public void Reset(bool visible)
    {
        IsTargetVisible = visible;
        CurrentAlpha = visible ? 1f : 0f;
    }
}
