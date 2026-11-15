using System.Text.Json;

namespace SmartAutoDimensioner.Models;

/// <summary>A point or direction in plan, in millimetres (model X/Y).</summary>
public readonly record struct Pt2(double X, double Y);

/// <summary>An axis-aligned box in plan, in millimetres.</summary>
public sealed record Box2(double MinX, double MinY, double MaxX, double MaxY);

/// <summary>A grid as seen in plan: its two ends, or a flag when it is curved (curved grids aren't dimensioned).</summary>
public sealed record GridInfo(long Id, string Name, Pt2 Start, Pt2 End, bool IsCurved);

/// <summary>
/// A straight wall's location line and width, and where its end faces are, in mm along the line from Start
/// (joins move them: an end is extended or trimmed by about half a wall width). Null: no end face to dimension to.
/// </summary>
public sealed record WallInfo(long Id, string TypeName, Pt2 Start, Pt2 End, double Width, double? StartAt = null, double? EndAt = null);

/// <summary>
/// A point-placed family instance (column, door, window): its position, facing and hand directions, host
/// wall, and how many references of each FamilyInstanceReferenceType it has.
/// </summary>
public sealed record InstanceInfo(long Id, string Family, string Type, Pt2 Position, Pt2 Facing, Pt2 Hand, long? HostId,
    IReadOnlyDictionary<string, int> References);

/// <summary>
/// Everything the planner needs from one plan view, as plain data in millimetres. Written by the in-Revit
/// FactDump to .ai/testdata/facts/, so the planner is tested on real data without Revit.
/// </summary>
public sealed record PlanSnapshot(
    string ViewName,
    string ViewType,
    int Scale,
    double LevelElevation,
    Pt2 RightDirection,
    Pt2 UpDirection,
    Box2? CropBox,
    IReadOnlyList<GridInfo> Grids,
    IReadOnlyList<WallInfo> Walls,
    IReadOnlyList<InstanceInfo> Columns,
    IReadOnlyList<InstanceInfo> Doors,
    IReadOnlyList<InstanceInfo> Windows)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static PlanSnapshot FromJson(string json) =>
        JsonSerializer.Deserialize<PlanSnapshot>(json, Json) ?? throw new FormatException("Empty plan snapshot");
}
