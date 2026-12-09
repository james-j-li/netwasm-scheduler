using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// 0.7.0 part 3: the few sorts the engine and the timeline need, written out. <c>List.Sort</c> and <c>Array.Sort</c> bring a
/// generic sort helper into the WebAssembly download for each element type (about 3.5 KB each); these are a few hundred
/// bytes together. Stable merge sorts: equal keys keep their order.
/// </summary>
internal static class Sorting
{
    /// <summary>Sorts the first <paramref name="n"/> items of <paramref name="a"/> by <paramref name="compare"/>.</summary>
    public static void By(int[] a, int n, Comparison<int> compare)
    {
        if (n < 2)
        {
            return;
        }

        var tmp = new int[n];
        for (var width = 1; width < n; width *= 2)
        {
            for (var lo = 0; lo < n - width; lo += 2 * width)
            {
                var mid = lo + width;
                var hi = Math.Min(lo + 2 * width, n);
                if (compare(a[mid - 1], a[mid]) <= 0)
                {
                    continue; // already in order
                }

                int i = lo, j = mid, k = lo;
                while (i < mid && j < hi)
                {
                    tmp[k++] = compare(a[j], a[i]) < 0 ? a[j++] : a[i++];
                }

                while (i < mid)
                {
                    tmp[k++] = a[i++];
                }

                while (j < hi)
                {
                    tmp[k++] = a[j++];
                }

                Array.Copy(tmp, lo, a, lo, hi - lo);
            }
        }
    }

    private static readonly Comparison<int> Ascending = (x, y) => x.CompareTo(y);

    /// <summary>Sorts ascending.</summary>
    public static void Ints(int[] a) => By(a, a.Length, Ascending);

    /// <summary>Sorts the list in place, by <paramref name="compare"/> (ascending when null).</summary>
    public static void Ints(List<int> list, Comparison<int>? compare = null)
    {
        var a = list.ToArray();
        By(a, a.Length, compare ?? Ascending);
        for (var i = 0; i < a.Length; i++)
        {
            list[i] = a[i];
        }
    }

    /// <summary>Sorts pairs by their first item, then their second.</summary>
    public static void Pairs(List<(int, int)> list)
    {
        if (list.Count < 2)
        {
            return;
        }

        var a = list.ToArray();
        var order = new int[a.Length];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        By(order, order.Length, (x, y) => a[x].Item1 != a[y].Item1 ? a[x].Item1.CompareTo(a[y].Item1) : a[x].Item2.CompareTo(a[y].Item2));
        for (var i = 0; i < order.Length; i++)
        {
            list[i] = a[order[i]];
        }
    }

    /// <summary>Sorts the list in place by <paramref name="compare"/>.</summary>
    public static void Events(List<ScheduledEvent> list, Comparison<ScheduledEvent> compare)
    {
        var n = list.Count;
        if (n < 2)
        {
            return;
        }

        // Mostly in order already (a resource's events after an edit): check first.
        var sorted = true;
        for (var i = 1; i < n && sorted; i++)
        {
            sorted = compare(list[i - 1], list[i]) <= 0;
        }

        if (sorted)
        {
            return;
        }

        var a = list.ToArray();
        var order = new int[n];
        for (var i = 0; i < n; i++)
        {
            order[i] = i;
        }

        By(order, n, (x, y) => compare(a[x], a[y]));
        for (var i = 0; i < n; i++)
        {
            list[i] = a[order[i]];
        }
    }
}
