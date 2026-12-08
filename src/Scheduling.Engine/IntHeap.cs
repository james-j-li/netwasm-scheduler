using System;

namespace Scheduling;

/// <summary>
/// A binary min-heap of ids ordered by a comparison, for the passes that take the next id in some order
/// (levelling, the late-start walk). One small non-generic type instead of a SortedSet of tuples: in
/// WebAssembly every generic instantiation is code in the download. Ids must compare unequal to each
/// other (the comparisons used here end on the id), so the order is the same as a sorted set's.
/// </summary>
internal sealed class IntHeap(Comparison<int> compare)
{
    private int[] _items = new int[16];

    public int Count { get; private set; }

    public void Push(int id)
    {
        if (Count == _items.Length)
        {
            Array.Resize(ref _items, Count * 2);
        }

        var i = Count++;
        while (i > 0)
        {
            var parent = (i - 1) >> 1;
            if (compare(_items[parent], id) <= 0)
            {
                break;
            }

            _items[i] = _items[parent];
            i = parent;
        }

        _items[i] = id;
    }

    public int Pop()
    {
        var top = _items[0];
        var last = _items[--Count];
        var i = 0;
        while (true)
        {
            var child = 2 * i + 1;
            if (child >= Count)
            {
                break;
            }

            if (child + 1 < Count && compare(_items[child + 1], _items[child]) < 0)
            {
                child++;
            }

            if (compare(last, _items[child]) <= 0)
            {
                break;
            }

            _items[i] = _items[child];
            i = child;
        }

        if (Count > 0)
        {
            _items[i] = last;
        }

        return top;
    }
}
