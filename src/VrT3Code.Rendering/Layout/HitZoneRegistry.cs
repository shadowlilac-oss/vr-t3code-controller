using SkiaSharp;

namespace VrT3Code.Rendering.Layout;

/// <summary>
/// Collects interactive VR hit zones per frame during rendering so hit-testing always matches visual geometry.
/// </summary>
public sealed class HitZoneRegistry
{
    private readonly List<HitZone> _zones = new(32);

    public IReadOnlyList<HitZone> Zones => _zones;

    public void Clear() => _zones.Clear();

    public void RegisterRect(string zoneId, HitActionKind action, SKRect bounds, string? targetId = null, int index = 0)
    {
        _zones.Add(new HitZone(zoneId, action, bounds, targetId, index, IsCircle: false));
    }

    public void RegisterCircle(string zoneId, HitActionKind action, float cx, float cy, float radius, string? targetId = null, int index = 0)
    {
        var rect = new SKRect(cx - radius, cy - radius, cx + radius, cy + radius);
        _zones.Add(new HitZone(zoneId, action, rect, targetId, index, IsCircle: true));
    }

    public HitZone? HitTest(float x, float y)
    {
        // Iterate in reverse so top-most drawn overlays (e.g. jump-to-bottom button) win first.
        for (int i = _zones.Count - 1; i >= 0; i--)
        {
            if (_zones[i].Contains(x, y))
            {
                return _zones[i];
            }
        }

        return null;
    }
}
