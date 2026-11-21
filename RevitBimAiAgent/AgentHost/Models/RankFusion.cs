namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>Reciprocal rank fusion: an item's score is the sum of 1 / (k + rank) over the lists it is in. Pure.</summary>
public static class RankFusion
{
    /// <summary>The usual constant (Cormack et al. 2009): ranks far down a list still count a little.</summary>
    public const int DefaultK = 60;

    /// <summary>
    /// The items of all lists, best first. Ties keep the order in which items were first met (earlier lists first),
    /// so the result is stable.
    /// </summary>
    public static IReadOnlyList<T> Merge<T>(IReadOnlyList<IReadOnlyList<T>> lists, Func<T, string> key, int k = DefaultK)
    {
        var scores = new Dictionary<string, (T Item, double Score, int First)>(StringComparer.Ordinal);
        int met = 0;
        foreach (IReadOnlyList<T> list in lists)
        {
            for (int rank = 0; rank < list.Count; rank++)
            {
                string id = key(list[rank]);
                double add = 1.0 / (k + rank + 1);
                scores[id] = scores.TryGetValue(id, out var seen) ? (seen.Item, seen.Score + add, seen.First) : (list[rank], add, met++);
            }
        }

        return scores.Values.OrderByDescending(s => s.Score).ThenBy(s => s.First).Select(s => s.Item).ToList();
    }

    public static IReadOnlyList<T> Merge<T>(IReadOnlyList<T> a, IReadOnlyList<T> b, Func<T, string> key, int k = DefaultK) => Merge([a, b], key, k);
}
