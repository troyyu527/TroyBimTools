namespace SmartAutoDimensioner.Models;

/// <summary>The kinds of reference the writer turns into a Revit Reference.</summary>
public enum RefKind
{
    /// <summary>The grid itself (new Reference(grid)).</summary>
    Grid,

    /// <summary>A family instance's CenterLeftRight plane (its normal is the instance's hand direction).</summary>
    CenterLeftRight,

    /// <summary>A family instance's CenterFrontBack plane (its normal is the instance's facing direction).</summary>
    CenterFrontBack,

    /// <summary>The end face at a wall's location-line start.</summary>
    WallStart,

    /// <summary>The end face at a wall's location-line end.</summary>
    WallEnd,
}

/// <summary>One reference of a dimension string: the element and which of its references to use.</summary>
public readonly record struct RefKey(long ElementId, RefKind Kind)
{
    public override string ToString() => $"{ElementId}:{Kind}";
}

/// <summary>The kinds of string the planner makes (F3–F5).</summary>
public enum StringKind
{
    GridBays,
    GridOverall,
    ColumnRow,
    Openings,
}

/// <summary>
/// One planned dimension string: its references in order along the line, the dimension line from the first
/// to the last reference (model mm, plan X/Y), and the expected segment values (mm), which Revit's
/// dimension must equal (N2) and the preview draws (F10).
/// </summary>
public sealed record DimensionString(StringKind Kind, string Label, IReadOnlyList<RefKey> Refs, Pt2 LineStart, Pt2 LineEnd,
    IReadOnlyList<double> Segments)
{
    /// <summary>The sum of the segments: the distance from the first to the last reference.</summary>
    public double Total => Segments.Sum();

    /// <summary>
    /// The same string without the references that match (e.g. a wall end Revit refuses), with the line and
    /// segments recalculated from the remaining references' positions; null when fewer than two remain.
    /// </summary>
    public DimensionString? Without(Func<RefKey, bool> drop, string labelSuffix)
    {
        double length = Total;
        Pt2 along = length < 1e-9 ? new Pt2(0, 0) : PlanGeometry.Scale(PlanGeometry.Sub(LineEnd, LineStart), 1 / length);
        var at = new List<double> { 0 };
        foreach (double segment in Segments)
        {
            at.Add(at[^1] + segment);
        }

        var kept = Refs.Select((r, i) => (Ref: r, At: at[i])).Where(x => !drop(x.Ref)).ToList();
        if (kept.Count < 2 || kept.Count == Refs.Count)
        {
            return null;
        }

        return new DimensionString(Kind, Label + labelSuffix, kept.Select(k => k.Ref).ToList(),
            PlanGeometry.Add(LineStart, PlanGeometry.Scale(along, kept[0].At)), PlanGeometry.Add(LineStart, PlanGeometry.Scale(along, kept[^1].At)),
            PlanGeometry.Segments(kept.Select(k => k.At).ToList()));
    }

    /// <summary>
    /// What to try when Revit refuses an openings string: without the wall's start face, without its end face,
    /// then without both. Other strings have no fallback.
    /// </summary>
    public IEnumerable<DimensionString> Fallbacks()
    {
        if (Kind != StringKind.Openings)
        {
            yield break;
        }

        foreach (var (drop, suffix) in new (Func<RefKey, bool>, string)[]
                 {
                     (r => r.Kind == RefKind.WallStart, ", without the wall's start face"),
                     (r => r.Kind == RefKind.WallEnd, ", without the wall's end face"),
                     (r => r.Kind is RefKind.WallStart or RefKind.WallEnd, ", without the wall's end faces"),
                 })
        {
            if (Without(drop, suffix) is { } fallback)
            {
                yield return fallback;
            }
        }
    }
}
