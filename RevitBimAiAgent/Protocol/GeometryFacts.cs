namespace RevitBimAiAgent.Protocol;

// Geometry code checks (Step 7): Revit reads room outlines, obstacles and doors in plan (millimetres, model
// coordinates); the host computes turning space and door clearances; the add-in draws the results in the view.

/// <summary>A point in plan, millimetres.</summary>
public sealed record Pt(double X, double Y);

/// <summary>Which rooms: in a scope, optionally on one level, whose name or number contains one of <see cref="Rooms"/>'s words.</summary>
/// <param name="Rooms">Words separated by "|" or ","; default <see cref="AccessibleRooms"/> (Q7.2: by name, a setting).</param>
public sealed record RoomScopeArgs(string? Scope = null, string? Level = null, string? Rooms = null)
{
    public const string AccessibleRooms = "toilet|restroom|washroom|bath|wc|lavatory|accessible";

    [System.Text.Json.Serialization.JsonIgnore]
    public string[] Words => (string.IsNullOrWhiteSpace(Rooms) ? AccessibleRooms : Rooms)
        .Split(['|', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>Something in a room that a wheelchair can't pass: its plan outline, or its bounding box when that is all Revit gave.</summary>
public sealed record Obstacle(long Id, string Name, string Category, IReadOnlyList<Pt> Outline, bool IsBoundingBox);

/// <summary>A room in plan: its boundary loops (the first is the outside, the rest are holes such as columns) and its obstacles.</summary>
/// <param name="ElevationMm">The level's elevation, where results are drawn.</param>
public sealed record RoomGeometry(long Id, string Name, string Number, string? Level, double ElevationMm, IReadOnlyList<IReadOnlyList<Pt>> Loops,
    IReadOnlyList<Obstacle> Obstacles);

/// <summary>
/// A door in plan: its location (wall centre line), width, Revit's facing and hand orientations (unit vectors, flips
/// included), the host wall's thickness, and the rooms on its facing side and on its back side.
/// </summary>
public sealed record DoorGeometry(long Id, string Name, string? Mark, string? Level, double ElevationMm, Pt Location, double WidthMm, Pt Facing, Pt Hand,
    double WallThicknessMm, long? FacingRoom, long? BackRoom);

/// <summary>Doors and the rooms on either side of them.</summary>
public sealed record DoorGeometryPage(string Scope, IReadOnlyList<DoorGeometry> Doors, IReadOnlyList<RoomGeometry> Rooms);

/// <summary>A result to draw: a closed polygon (a circle is a polygon too) at an elevation, green when it passes, red when not.</summary>
public sealed record CheckShape(IReadOnlyList<Pt> Points, double ElevationMm, bool Pass);

public sealed record CheckShapesArgs(IReadOnlyList<CheckShape> Shapes);

public sealed record CheckShapesResult(int Shapes, int Lines);
