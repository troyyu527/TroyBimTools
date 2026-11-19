namespace RevitBimAiAgent.Protocol;

/// <summary>
/// A list result kept small for the model: at most <see cref="MaxRows"/> items, with the full count and a note
/// when some were left out.
/// </summary>
public sealed record RowPage<T>(int Total, IReadOnlyList<T> Items, string? Note = null)
{
    public const int MaxRows = 50;

    /// <summary>The first <see cref="MaxRows"/> of <paramref name="source"/> (converted with <paramref name="toRow"/>; the rest are only counted).</summary>
    public static RowPage<T> Of<TSource>(IEnumerable<TSource> source, Func<TSource, T> toRow)
    {
        var items = new List<T>();
        int total = 0;
        foreach (TSource item in source)
        {
            if (total < MaxRows)
            {
                items.Add(toRow(item));
            }

            total++;
        }

        string? note = total > MaxRows ? $"Showing the first {MaxRows} of {total}. Narrow the search (level, parameter, type) to see others." : null;
        return new RowPage<T>(total, items, note);
    }

    public static RowPage<T> Of(IEnumerable<T> source) => Of(source, item => item);
}
