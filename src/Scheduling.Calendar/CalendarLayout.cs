namespace Scheduling.Calendar;

/// <summary>
/// 0.8.0: the calendar's two layouts, as plain arrays (no allocation per item): events side by side in a day column, and
/// bars in lanes across days. Public so a host (or a test) can check them; the view uses them through <see cref="CalendarModel"/>.
/// </summary>
public static class CalendarLayout
{
    /// <summary>
    /// Events that overlap in a day column share its width. Items are [<paramref name="top"/>, <paramref name="bottom"/>)
    /// (any unit; bottom after top). They are taken by start, the longest first; a cluster is a run of items that overlap
    /// one another through each other; in a cluster each item takes the first column free at its start
    /// (<paramref name="column"/>), the cluster has <paramref name="columns"/> columns, and an item may also cover the
    /// free columns to its right (<paramref name="span"/>, 1 or more). <paramref name="order"/> is scratch space (n long).
    /// </summary>
    public static void Columns(int n, int[] top, int[] bottom, int[] order, int[] column, int[] columns, int[] span)
    {
        for (var i = 0; i < n; i++)
        {
            order[i] = i;
        }

        SortByStart(order, n, top, bottom);
        var colEnd = new int[Math.Max(4, n)];
        var clusterStart = 0;
        var clusterEnd = int.MinValue;
        var used = 0;
        for (var k = 0; k <= n; k++)
        {
            var i = k < n ? order[k] : -1;
            if (k == n || top[i] >= clusterEnd)
            {
                // The cluster before closes: every item learns the cluster's width and how far it may spread.
                if (k > clusterStart)
                {
                    Close(order, clusterStart, k, used, top, bottom, column, columns, span);
                }

                if (k == n)
                {
                    break;
                }

                clusterStart = k;
                clusterEnd = int.MinValue;
                used = 0;
            }

            var c = 0;
            while (c < used && colEnd[c] > top[i])
            {
                c++;
            }

            if (c == used)
            {
                used++;
            }

            colEnd[c] = bottom[i];
            column[i] = c;
            if (bottom[i] > clusterEnd)
            {
                clusterEnd = bottom[i];
            }
        }
    }

    private static void Close(int[] order, int from, int to, int used, int[] top, int[] bottom, int[] column, int[] columns, int[] span)
    {
        for (var a = from; a < to; a++)
        {
            var i = order[a];
            columns[i] = used;
            // The nearest column to its right held by an item it overlaps.
            var stop = used;
            for (var b = from; b < to; b++)
            {
                var j = order[b];
                if (column[j] > column[i] && column[j] < stop && top[j] < bottom[i] && bottom[j] > top[i])
                {
                    stop = column[j];
                }
            }

            span[i] = stop - column[i];
        }
    }

    // By start, then the longer first, then the index (stable): a merge sort, no comparer delegate.
    private static void SortByStart(int[] order, int n, int[] top, int[] bottom)
    {
        if (n < 2)
        {
            return;
        }

        var tmp = new int[n];
        for (var width = 1; width < n; width *= 2)
        {
            for (var lo = 0; lo < n; lo += 2 * width)
            {
                var mid = Math.Min(lo + width, n);
                var hi = Math.Min(lo + 2 * width, n);
                int a = lo, b = mid, o = lo;
                while (a < mid && b < hi)
                {
                    tmp[o++] = Before(order[b], order[a], top, bottom) ? order[b++] : order[a++];
                }

                while (a < mid)
                {
                    tmp[o++] = order[a++];
                }

                while (b < hi)
                {
                    tmp[o++] = order[b++];
                }
            }

            Array.Copy(tmp, order, n);
        }
    }

    private static bool Before(int x, int y, int[] top, int[] bottom) =>
        top[x] != top[y] ? top[x] < top[y] : bottom[x] != bottom[y] ? bottom[x] > bottom[y] : x < y;

    /// <summary>
    /// Bars across days in lanes: item i covers days [<paramref name="first"/>[i], <paramref name="last"/>[i]] (0 to
    /// <paramref name="days"/> - 1). Items are taken in their order (sort them first: by first day, the longest first) and each
    /// takes the lowest lane free on all its days, below <paramref name="maxLanes"/>; one that finds none gets -1. Returns
    /// how many lanes are used.
    /// </summary>
    public static int Lanes(int n, int[] first, int[] last, int days, int maxLanes, int[] lane)
    {
        // A bit per day for each lane (a week, or a few weeks: at most 63 days).
        Span<long> busy = maxLanes <= 64 ? stackalloc long[Math.Max(1, maxLanes)] : new long[maxLanes];
        busy.Clear();
        var used = 0;
        for (var i = 0; i < n; i++)
        {
            var d0 = Math.Max(0, first[i]);
            var d1 = Math.Min(days - 1, last[i]);
            if (d1 < d0)
            {
                lane[i] = -1;
                continue;
            }

            var mask = (d1 - d0 >= 63 ? -1L : ((1L << (d1 - d0 + 1)) - 1)) << d0;
            lane[i] = -1;
            for (var l = 0; l < maxLanes; l++)
            {
                if ((busy[l] & mask) == 0)
                {
                    busy[l] |= mask;
                    lane[i] = l;
                    used = Math.Max(used, l + 1);
                    break;
                }
            }
        }

        return used;
    }

    /// <summary>
    /// How many lanes of a day show when it has <paramref name="count"/> items and room for <paramref name="capacity"/>
    /// rows: all of them when they fit, else one fewer (the last row says "+n more").
    /// </summary>
    public static int VisibleLanes(int count, int capacity) => count <= capacity ? capacity : Math.Max(0, capacity - 1);
}
