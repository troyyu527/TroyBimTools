namespace ParameterSyncPro.Models;

/// <summary>
/// Pure helpers for the parameter picker: merging what several elements report into one catalog,
/// ordering, and the search box. No Revit types.
/// </summary>
public static class ParameterCatalog
{
    /// <summary>
    /// One entry per key and kind. A parameter that is read-only on some elements and writable on others
    /// is listed as writable (the preview reports the read-only ones per cell later).
    /// </summary>
    public static IReadOnlyList<ParameterInfo> Merge(IEnumerable<ParameterInfo> seen) =>
        Sort(seen.GroupBy(p => (p.Key, p.IsType))
            .Select(g => g.First() with { IsReadOnly = g.All(p => p.IsReadOnly) }));

    /// <summary>Instance parameters first, then type parameters; each by name, ignoring case.</summary>
    public static IReadOnlyList<ParameterInfo> Sort(IEnumerable<ParameterInfo> parameters) =>
        parameters.OrderBy(p => p.IsType).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Key, StringComparer.Ordinal).ToList();

    /// <summary>The parameters whose name contains every word of the search text, ignoring case.</summary>
    public static IReadOnlyList<ParameterInfo> Search(IEnumerable<ParameterInfo> parameters, string? text)
    {
        string[] words = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parameters.Where(p => words.All(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    /// <summary>
    /// Whether the sync may write it: Revit says it is writable, and it isn't an ElementId value (F7: those
    /// are exported for reference only; changing a family, level or phase is not a value edit).
    /// </summary>
    public static bool IsWritable(ParameterInfo p) => !p.IsReadOnly && p.StorageType != "ElementId";

    /// <summary>A short description for the picker: "Text", "Length (feet fractional inches)", "Element (read-only)"…</summary>
    public static string Describe(ParameterInfo p)
    {
        string kind = p.StorageType switch
        {
            "String" => "Text",
            "Integer" when p.SpecTypeId?.Contains("bool", StringComparison.OrdinalIgnoreCase) == true => "Yes/No",
            "Integer" => "Integer",
            "ElementId" => "Element",
            "Double" => SpecName(p.SpecTypeId) + UnitSuffix(p.UnitTypeId),
            _ => p.StorageType,
        };
        return IsWritable(p) ? kind : kind + " (read-only)";
    }

    /// <summary>"autodesk.spec.aec:length-2.0.0" → "Length".</summary>
    internal static string SpecName(string? specTypeId)
    {
        if (string.IsNullOrEmpty(specTypeId))
        {
            return "Number";
        }

        string name = specTypeId[(specTypeId.LastIndexOf(':') + 1)..];
        int dash = name.IndexOf('-');
        name = dash > 0 ? name[..dash] : name;
        return name.Length == 0 ? "Number" : char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>"autodesk.unit.unit:feetFractionalInches-1.0.0" → " (feet fractional inches)".</summary>
    private static string UnitSuffix(string? unitTypeId)
    {
        if (string.IsNullOrEmpty(unitTypeId))
        {
            return "";
        }

        string name = unitTypeId[(unitTypeId.LastIndexOf(':') + 1)..];
        int dash = name.IndexOf('-');
        name = dash > 0 ? name[..dash] : name;
        var words = new System.Text.StringBuilder();
        foreach (char ch in name)
        {
            if (char.IsUpper(ch) && words.Length > 0)
            {
                words.Append(' ');
            }

            words.Append(char.ToLowerInvariant(ch));
        }

        return " (" + words + ")";
    }
}
