namespace SmartAutoDimensioner.Models;

/// <summary>Which targets the user ticked (F2). They limit both a Run on the whole view and what Pick can select.</summary>
public sealed record DimensionTargets(bool Grids = true, bool Columns = true, bool Doors = true, bool Windows = true, bool Walls = true, bool Framing = true);

/// <summary>
/// The planner's settings: the user's offset in paper millimetres (F6) and the view scale that turns it into
/// model millimetres, plus the tolerances used to group, merge and classify references.
/// </summary>
public sealed record DimensionOptions(
    double OffsetPaperMm = 10,
    int Scale = 100,
    double AngleToleranceDegrees = 0.5,
    double MergeToleranceMm = 0.5,
    double RowToleranceMm = 100)
{
    /// <summary>The offset in model millimetres: paper mm × view scale (F6).</summary>
    public double ModelOffset => OffsetPaperMm * Scale;
}
