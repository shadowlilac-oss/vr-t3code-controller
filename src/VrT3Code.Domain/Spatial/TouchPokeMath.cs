using System.Numerics;

namespace VrT3Code.Domain.Spatial;

public enum PokeEventKind
{
    None = 0,
    Hover = 1,
    PressDown = 2,
    DragMove = 3,
    ClickRelease = 4,
    DragRelease = 5,
    HoverExit = 6,
}

public readonly record struct PokeInteractionEvent(
    PokeEventKind Kind,
    Vector2 NormalizedUv,
    Vector2 DeltaUv);

/// <summary>
/// Stable depth-hysteresis touch/poke state machine with drag deadzone.
/// Produces clean press/drag/click transitions with zero vibration or accidental taps.
/// </summary>
public sealed class TouchPokeMath
{
    private readonly float _hoverMaxMeters;
    private readonly float _pressEnterMeters;
    private readonly float _pressExitMeters;
    private readonly float _dragDeadzoneUv;

    private bool _isHovering;
    private bool _isPressed;
    private bool _isDragging;
    private Vector2 _pressStartUv;
    private Vector2 _lastUv;

    public TouchPokeMath(
        float hoverMaxMeters = 0.08f,
        float pressEnterMeters = 0.008f,
        float pressExitMeters = 0.018f,
        float dragDeadzoneUv = 0.022f)
    {
        _hoverMaxMeters = hoverMaxMeters;
        _pressEnterMeters = pressEnterMeters;
        _pressExitMeters = pressExitMeters;
        _dragDeadzoneUv = dragDeadzoneUv;
    }

    public bool IsHovering => _isHovering;

    public bool IsPressed => _isPressed;

    public bool IsDragging => _isDragging;

    public PokeInteractionEvent Update(bool isInsideBounds, Vector2 normalizedUv, float signedDistanceMeters)
    {
        if (!isInsideBounds || signedDistanceMeters > _hoverMaxMeters || signedDistanceMeters < -0.05f)
        {
            if (_isPressed)
            {
                bool wasDrag = _isDragging;
                Reset();
                return new PokeInteractionEvent(
                    wasDrag ? PokeEventKind.DragRelease : PokeEventKind.HoverExit,
                    _lastUv,
                    Vector2.Zero);
            }

            if (_isHovering)
            {
                Reset();
                return new PokeInteractionEvent(PokeEventKind.HoverExit, _lastUv, Vector2.Zero);
            }

            return new PokeInteractionEvent(PokeEventKind.None, normalizedUv, Vector2.Zero);
        }

        _isHovering = true;
        Vector2 delta = normalizedUv - _lastUv;
        _lastUv = normalizedUv;

        if (!_isPressed)
        {
            if (signedDistanceMeters <= _pressEnterMeters)
            {
                _isPressed = true;
                _isDragging = false;
                _pressStartUv = normalizedUv;
                return new PokeInteractionEvent(PokeEventKind.PressDown, normalizedUv, Vector2.Zero);
            }

            return new PokeInteractionEvent(PokeEventKind.Hover, normalizedUv, Vector2.Zero);
        }

        if (signedDistanceMeters >= _pressExitMeters)
        {
            bool wasDrag = _isDragging;
            _isPressed = false;
            _isDragging = false;
            return new PokeInteractionEvent(
                wasDrag ? PokeEventKind.DragRelease : PokeEventKind.ClickRelease,
                normalizedUv,
                Vector2.Zero);
        }

        if (!_isDragging && Vector2.Distance(normalizedUv, _pressStartUv) >= _dragDeadzoneUv)
        {
            _isDragging = true;
        }

        if (_isDragging)
        {
            return new PokeInteractionEvent(PokeEventKind.DragMove, normalizedUv, delta);
        }

        return new PokeInteractionEvent(PokeEventKind.Hover, normalizedUv, Vector2.Zero);
    }

    public void Reset()
    {
        _isHovering = false;
        _isPressed = false;
        _isDragging = false;
        _pressStartUv = Vector2.Zero;
    }
}

/// <summary>
/// Analog trigger hysteresis state machine for second-controller laser ray clicking and drag-scrolling.
/// </summary>
public sealed class RayPointerMath
{
    private readonly float _pressThreshold;
    private readonly float _releaseThreshold;
    private readonly float _dragDeadzoneUv;

    private bool _isHovering;
    private bool _isPressed;
    private bool _isDragging;
    private Vector2 _pressStartUv;
    private Vector2 _lastUv;

    public RayPointerMath(
        float pressThreshold = 0.55f,
        float releaseThreshold = 0.35f,
        float dragDeadzoneUv = 0.022f)
    {
        _pressThreshold = pressThreshold;
        _releaseThreshold = releaseThreshold;
        _dragDeadzoneUv = dragDeadzoneUv;
    }

    public bool IsHovering => _isHovering;

    public bool IsPressed => _isPressed;

    public PokeInteractionEvent Update(bool isHit, Vector2 normalizedUv, float triggerValue)
    {
        if (!isHit)
        {
            if (_isPressed)
            {
                bool wasDrag = _isDragging;
                Reset();
                return new PokeInteractionEvent(
                    wasDrag ? PokeEventKind.DragRelease : PokeEventKind.HoverExit,
                    _lastUv,
                    Vector2.Zero);
            }

            if (_isHovering)
            {
                Reset();
                return new PokeInteractionEvent(PokeEventKind.HoverExit, _lastUv, Vector2.Zero);
            }

            return new PokeInteractionEvent(PokeEventKind.None, normalizedUv, Vector2.Zero);
        }

        _isHovering = true;
        Vector2 delta = normalizedUv - _lastUv;
        _lastUv = normalizedUv;

        if (!_isPressed)
        {
            if (triggerValue >= _pressThreshold)
            {
                _isPressed = true;
                _isDragging = false;
                _pressStartUv = normalizedUv;
                return new PokeInteractionEvent(PokeEventKind.PressDown, normalizedUv, Vector2.Zero);
            }

            return new PokeInteractionEvent(PokeEventKind.Hover, normalizedUv, Vector2.Zero);
        }

        if (triggerValue <= _releaseThreshold)
        {
            bool wasDrag = _isDragging;
            _isPressed = false;
            _isDragging = false;
            return new PokeInteractionEvent(
                wasDrag ? PokeEventKind.DragRelease : PokeEventKind.ClickRelease,
                normalizedUv,
                Vector2.Zero);
        }

        if (!_isDragging && Vector2.Distance(normalizedUv, _pressStartUv) >= _dragDeadzoneUv)
        {
            _isDragging = true;
        }

        if (_isDragging)
        {
            return new PokeInteractionEvent(PokeEventKind.DragMove, normalizedUv, delta);
        }

        return new PokeInteractionEvent(PokeEventKind.Hover, normalizedUv, Vector2.Zero);
    }

    public void Reset()
    {
        _isHovering = false;
        _isPressed = false;
        _isDragging = false;
        _pressStartUv = Vector2.Zero;
    }
}
