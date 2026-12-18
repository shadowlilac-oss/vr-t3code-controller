using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.State;

/// <summary>
/// Strictly FIFO pending input queue ordered by arrival sequence, mirroring T3 Code's input override queue.
/// </summary>
public sealed class PendingInputQueue
{
    private readonly List<PendingInputItem> _items = new();
    private long _nextSequence;

    public int Count => _items.Count;

    public IReadOnlyList<PendingInputItem> Snapshot()
    {
        return _items.ToArray();
    }

    public PendingInputItem? PeekAt(int index)
    {
        if (_items.Count == 0)
        {
            return null;
        }

        int clamped = Math.Clamp(index, 0, _items.Count - 1);
        return _items[clamped];
    }

    public PendingInputItem EnqueueOrUpdate(PendingInputItem item)
    {
        int existingIndex = _items.FindIndex(x => string.Equals(x.RequestId, item.RequestId, StringComparison.Ordinal));
        if (existingIndex >= 0)
        {
            long preservedSequence = _items[existingIndex].ArrivalSequence;
            PendingInputItem updated = item with { ArrivalSequence = preservedSequence };
            _items[existingIndex] = updated;
            return updated;
        }

        long sequence = item.ArrivalSequence > 0 ? item.ArrivalSequence : ++_nextSequence;
        if (sequence > _nextSequence)
        {
            _nextSequence = sequence;
        }

        PendingInputItem sequenced = item with { ArrivalSequence = sequence };
        _items.Add(sequenced);
        SortByArrival();
        return sequenced;
    }

    public bool Remove(string requestId)
    {
        int removed = _items.RemoveAll(x => string.Equals(x.RequestId, requestId, StringComparison.Ordinal));
        return removed > 0;
    }

    public void ReplaceAllPreservingArrivalOrder(IEnumerable<PendingInputItem> incoming)
    {
        var incomingById = new Dictionary<string, PendingInputItem>(StringComparer.Ordinal);
        foreach (PendingInputItem item in incoming)
        {
            incomingById[item.RequestId] = item;
        }

        var existingSequences = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (PendingInputItem existing in _items)
        {
            existingSequences[existing.RequestId] = existing.ArrivalSequence;
        }

        _items.Clear();
        foreach (PendingInputItem item in incomingById.Values.OrderBy(x => x.CreatedAt).ThenBy(x => x.RequestId, StringComparer.Ordinal))
        {
            long seq = existingSequences.TryGetValue(item.RequestId, out long priorSeq)
                ? priorSeq
                : (item.ArrivalSequence > 0 ? item.ArrivalSequence : ++_nextSequence);

            if (seq > _nextSequence)
            {
                _nextSequence = seq;
            }

            _items.Add(item with { ArrivalSequence = seq });
        }

        SortByArrival();
    }

    private void SortByArrival()
    {
        _items.Sort(static (a, b) =>
        {
            int seqCompare = a.ArrivalSequence.CompareTo(b.ArrivalSequence);
            return seqCompare != 0
                ? seqCompare
                : a.CreatedAt.CompareTo(b.CreatedAt);
        });
    }
}
