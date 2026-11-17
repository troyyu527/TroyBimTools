namespace SmartAutoDimensioner.Models;

/// <summary>The kinds of reference the writer turns into a Revit Reference: an element's centerline.</summary>
public enum RefKind
{
    /// <summary>The grid itself (new Reference(grid)).</summary>
    Grid,

    /// <summary>A family instance's CenterLeftRight plane (its normal is the instance's hand direction).</summary>
    CenterLeftRight,

    /// <summary>A family instance's CenterFrontBack plane (its normal is the instance's facing direction).</summary>
    CenterFrontBack,

    /// <summary>A wall's centerline (its location line), from the wall's geometry.</summary>
    WallCenter,
}

/// <summary>One reference of a dimension string: the element and which of its references to use.</summary>
public readonly record struct RefKey(long ElementId, RefKind Kind)
{
    public override string ToString() => $"{ElementId}:{Kind}";
}

/// <summary>The two strings made for each set of parallel centerlines.</summary>
public enum StringKind
{
    /// <summary>Each centerline to the next.</summary>
    CenterToCenter,

    /// <summary>The first centerline to the last.</summary>
    Overall,
}

/// <summary>
/// One planned dimension string: its references in order along the line, the dimension line from the first
/// to the last reference (model mm, plan X/Y), and the expected segment values (mm), which Revit's
/// dimension must equal (N2); the live offset moves the dimension onto a new line of the same string (F10).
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
    /// What to try when Revit refuses a string: the same string without the wall centerlines (the least
    /// certain references); the fallback's name says what it left out.
    /// </summary>
    public IEnumerable<DimensionString> Fallbacks()
    {
        if (Without(r => r.Kind == RefKind.WallCenter, ", without wall centerlines") is { } noWalls)
        {
            yield return noWalls;
        }
    }
}
