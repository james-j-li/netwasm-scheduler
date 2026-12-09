using Scheduling;

namespace Scheduling.Tests;

/// <summary>0.7.0 part 3: the hand-written sorts give what List.Sort gives (and keep equal keys in order).</summary>
public class SortingTests
{
    [Fact]
    public void Random_lists_sort_as_List_Sort_does()
    {
        var rng = new Random(7);
        for (var run = 0; run < 300; run++)
        {
            var n = rng.Next(0, 200);
            var ints = Enumerable.Range(0, n).Select(_ => rng.Next(-50, 50)).ToList();
            var expected = ints.ToList();
            expected.Sort();
            var got = ints.ToList();
            Sorting.Ints(got);
            Assert.Equal(expected, got);

            var desc = ints.ToList();
            Sorting.Ints(desc, (a, b) => b.CompareTo(a));
            Assert.Equal(expected.AsEnumerable().Reverse(), desc);

            var pairs = Enumerable.Range(0, n).Select(_ => (rng.Next(5), rng.Next(5))).ToList();
            var pe = pairs.ToList();
            pe.Sort();
            Sorting.Pairs(pairs);
            Assert.Equal(pe, pairs);

            // Stable: equal keys keep their order.
            var order = Enumerable.Range(0, n).ToArray();
            var keys = order.Select(_ => rng.Next(4)).ToArray();
            Sorting.By(order, order.Length, (a, b) => keys[a].CompareTo(keys[b]));
            Assert.Equal(Enumerable.Range(0, n).OrderBy(i => keys[i]).ToArray(), order);
        }
    }
}
