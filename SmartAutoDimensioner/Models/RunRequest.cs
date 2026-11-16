namespace SmartAutoDimensioner.Models;

/// <summary>
/// What the user asked Run to do: the ticked targets (F2), the offset in paper mm (F6; the pane sets it in inches), the
/// dimension type (F6; null = the project's default) and, in pick mode, the elements picked (F11; null = all visible).
/// </summary>
public sealed record RunRequest(DimensionTargets Targets, double OffsetPaperMm, long? DimensionTypeId = null, IReadOnlyCollection<long>? Picked = null);

/// <summary>A linear dimension type the user can choose (F6); IsDefault marks the project's default linear type.</summary>
public sealed record DimensionTypeChoice(long Id, string Name, bool IsDefault = false)
{
    public override string ToString() => Name;
}

/// <summary>Pick mode (F11): which categories may be picked.</summary>
public static class PickRules
{
    /// <summary>The BuiltInCategory names of the elements the user may pick: grids, walls, structural columns, doors, windows.</summary>
    public static readonly IReadOnlySet<string> Categories = new HashSet<string>(StringComparer.Ordinal)
    {
        "OST_Grids", "OST_Walls", "OST_StructuralColumns", "OST_Doors", "OST_Windows", "OST_StructuralFraming",
    };

    public static bool IsTarget(string builtInCategory) => Categories.Contains(builtInCategory);

    /// <summary>Whether an element of this category may be picked with these targets ticked (an unticked target can't be picked).</summary>
    public static bool IsTarget(string builtInCategory, DimensionTargets targets) => builtInCategory switch
    {
        "OST_Grids" => targets.Grids,
        "OST_Walls" => targets.Walls,
        "OST_StructuralColumns" => targets.Columns,
        "OST_Doors" => targets.Doors,
        "OST_Windows" => targets.Windows,
        "OST_StructuralFraming" => targets.Framing,
        _ => false,
    };

}
