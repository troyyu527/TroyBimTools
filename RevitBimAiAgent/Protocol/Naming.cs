namespace RevitBimAiAgent.Protocol;

/// <summary>Matching what a user (or the model) calls a category or view type to Revit's names, and sorting names.</summary>
public static class Naming
{
    /// <summary>
    /// The category in <paramref name="names"/> that <paramref name="requested"/> means: the same name (any case),
    /// its plural ("door" → "Doors", "stair" → "Stairs", "family" → "Families"), or its OST_ name ("OST_Walls").
    /// Null when none matches.
    /// </summary>
    public static string? PickCategory(string requested, IEnumerable<string> names)
    {
        string wanted = Normalize(requested);
        if (wanted.StartsWith("ost_", StringComparison.Ordinal))
        {
            wanted = wanted[4..];
        }

        string[] candidates = [wanted, wanted + "s", wanted + "es", wanted.EndsWith('y') ? wanted[..^1] + "ies" : wanted];
        List<string> all = names.ToList();
        foreach (string candidate in candidates)
        {
            string? hit = all.FirstOrDefault(n => Normalize(n) == candidate || Normalize(n).Replace(" ", "") == candidate.Replace(" ", ""));
            if (hit is not null)
            {
                return hit;
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="requested"/> means Revit's view type <paramref name="viewType"/> ("floor plan" = "FloorPlan", "3d" = "ThreeD", "sheet" = "DrawingSheet").</summary>
    public static bool IsViewType(string requested, string viewType)
    {
        string wanted = Normalize(requested).Replace(" ", "").Replace("_", "");
        string actual = viewType.ToLowerInvariant();
        return wanted == actual
            || wanted == actual + "s"
            || (wanted is "3d" or "3dview" && actual == "threed")
            || (wanted == "sheet" && actual == "drawingsheet")
            || (wanted == "plan" && actual == "floorplan");
    }

    /// <summary>Orders names as people do: "2" before "10", "A" before "B" (grids, levels, marks).</summary>
    public static readonly IComparer<string> Natural = Comparer<string>.Create(CompareNatural);

    private static string Normalize(string name) => string.Join(' ', name.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static int CompareNatural(string? a, string? b)
    {
        if (a is null || b is null)
        {
            return Comparer<string?>.Default.Compare(a, b);
        }

        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                string na = a[si..i].TrimStart('0'), nb = b[sj..j].TrimStart('0');
                int byLength = na.Length.CompareTo(nb.Length);
                if (byLength != 0) return byLength;
                int byDigits = string.CompareOrdinal(na, nb);
                if (byDigits != 0) return byDigits;
            }
            else
            {
                int byChar = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                if (byChar != 0) return byChar;
                i++;
                j++;
            }
        }

        int byRest = (a.Length - i).CompareTo(b.Length - j);
        return byRest != 0 ? byRest : string.CompareOrdinal(a, b);
    }
}
