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
}
