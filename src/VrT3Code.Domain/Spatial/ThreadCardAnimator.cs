using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.Spatial;

public readonly record struct AnimatedThreadCardSlot(
    ThreadSummary Thread,
    float VisualX,
    float TargetX,
    float Opacity);

/// <summary>
/// Smoothly animates thread card X positions when cards reorder (e.g., NeedsInput gliding to the front
/// and Done threads automatically gliding to the back).
/// </summary>
public sealed class ThreadCardAnimator
{
    private const float FollowRatePerSecond = 11.5f;
    private const float SnapEpsilonPx = 0.5f;

    private readonly Dictionary<string, float> _currentXByThreadId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _opacityByThreadId = new(StringComparer.Ordinal);

    public IReadOnlyList<AnimatedThreadCardSlot> Update(
        IReadOnlyList<ThreadSummary> orderedThreads,
        float cardWidth,
        float cardGap,
        float deltaSeconds)
    {
        float dt = Math.Clamp(deltaSeconds, 0f, 0.1f);
        float blend = 1f - MathF.Exp(-FollowRatePerSecond * dt);
        float stride = cardWidth + cardGap;

        var activeIds = new HashSet<string>(StringComparer.Ordinal);
        var result = new AnimatedThreadCardSlot[orderedThreads.Count];

        for (int i = 0; i < orderedThreads.Count; i++)
        {
            ThreadSummary thread = orderedThreads[i];
            activeIds.Add(thread.ThreadId);

            float targetX = i * stride;
            if (!_currentXByThreadId.TryGetValue(thread.ThreadId, out float currentX))
            {
                currentX = targetX;
            }
            else if (MathF.Abs(targetX - currentX) <= SnapEpsilonPx)
            {
                currentX = targetX;
            }
            else
            {
                currentX += (targetX - currentX) * blend;
            }

            if (!_opacityByThreadId.TryGetValue(thread.ThreadId, out float opacity))
            {
                opacity = 1f;
            }
            else if (opacity < 1f)
            {
                opacity = MathF.Min(1f, opacity + (dt * 6f));
            }

            _currentXByThreadId[thread.ThreadId] = currentX;
            _opacityByThreadId[thread.ThreadId] = opacity;

            result[i] = new AnimatedThreadCardSlot(thread, currentX, targetX, opacity);
        }

        // Prune settled/removed threads so stale positions don't accumulate
        if (_currentXByThreadId.Count > activeIds.Count)
        {
            foreach (string id in _currentXByThreadId.Keys.ToArray())
            {
                if (!activeIds.Contains(id))
                {
                    _currentXByThreadId.Remove(id);
                    _opacityByThreadId.Remove(id);
                }
            }
        }

        return result;
    }

    public bool HasActiveMotion(IReadOnlyList<AnimatedThreadCardSlot> slots)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (MathF.Abs(slots[i].TargetX - slots[i].VisualX) > SnapEpsilonPx)
            {
                return true;
            }
        }

        return false;
    }

    public void Reset()
    {
        _currentXByThreadId.Clear();
        _opacityByThreadId.Clear();
    }
}
