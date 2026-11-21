using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>Plan geometry for the checks, in millimetres. Pure.</summary>
public static class Plan
{
    /// <summary>Inside the room: inside its first loop and outside every other loop (holes).</summary>
    public static bool InRoom(Pt p, IReadOnlyList<IReadOnlyList<Pt>> loops) =>
        loops.Count > 0 && Inside(p, loops[0]) && loops.Skip(1).All(hole => !Inside(p, hole));

    /// <summary>Even-odd rule.</summary>
    public static bool Inside(Pt p, IReadOnlyList<Pt> polygon)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            Pt a = polygon[i], b = polygon[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    public static double DistanceToSegment(Pt p, Pt a, Pt b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double length2 = dx * dx + dy * dy;
        double t = length2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length2, 0, 1);
        double x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
        return Math.Sqrt(x * x + y * y);
    }

    public static IEnumerable<(Pt A, Pt B)> Edges(IReadOnlyList<Pt> polygon) =>
        polygon.Select((p, i) => (p, polygon[(i + 1) % polygon.Count]));

    public static bool SegmentsCross(Pt a, Pt b, Pt c, Pt d)
    {
        static double Cross(Pt o, Pt p, Pt q) => (p.X - o.X) * (q.Y - o.Y) - (p.Y - o.Y) * (q.X - o.X);
        double d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
    }

    /// <summary>Two polygons overlap: an edge crosses, or one has a point inside the other.</summary>
    public static bool Overlap(IReadOnlyList<Pt> a, IReadOnlyList<Pt> b) =>
        Edges(a).Any(e => Edges(b).Any(f => SegmentsCross(e.A, e.B, f.A, f.B)))
        || a.Any(p => Inside(p, b)) || b.Any(p => Inside(p, a));

    /// <summary>A circle as a closed polygon of <paramref name="segments"/> points.</summary>
    public static IReadOnlyList<Pt> Circle(Pt center, double radius, int segments = 48) =>
        Enumerable.Range(0, segments).Select(i => new Pt(center.X + radius * Math.Cos(2 * Math.PI * i / segments), center.Y + radius * Math.Sin(2 * Math.PI * i / segments))).ToList();
}

/// <summary>A room's turning space: the largest circle that fits, and whether it reaches the required diameter.</summary>
/// <param name="LargestDiameterMm">The largest free circle found (to within about 0.5 mm).</param>
public sealed record TurningSpaceResult(long RoomId, string Room, string? Level, bool Pass, double LargestDiameterMm, double RequiredDiameterMm, Pt? Center, double StepMm, string? Note);

/// <summary>
/// Wheelchair turning space (Step 7): samples the room's free floor on a grid and keeps the point farthest from every
/// boundary edge and obstacle, then refines it, so a room at the limit is judged to about half a millimetre. Pure.
/// </summary>
public static class TurningSpaceCheck
{
    /// <summary>The grid's step (a setting); coarser for big rooms so a check stays under ~200,000 samples.</summary>
    public const double DefaultStepMm = 25;

    public const int MaxSamples = 200_000;

    /// <summary>A diameter this close below the required one still passes (rounding of Revit's outlines).</summary>
    public const double ToleranceMm = 0.5;

    public static TurningSpaceResult Check(RoomGeometry room, double diameterMm, double stepMm = DefaultStepMm)
    {
        if (room.Loops.Count == 0 || room.Loops[0].Count < 3)
        {
            return new TurningSpaceResult(room.Id, Label(room), room.Level, false, 0, diameterMm, null, stepMm, "The room has no boundary (not placed or not enclosed).");
        }

        List<(Pt A, Pt B)> edges = [.. room.Loops.SelectMany(Plan.Edges), .. room.Obstacles.SelectMany(o => Plan.Edges(o.Outline))];
        double Clearance(Pt p) =>
            !Plan.InRoom(p, room.Loops) || room.Obstacles.Any(o => Plan.Inside(p, o.Outline)) ? -1 : edges.Min(e => Plan.DistanceToSegment(p, e.A, e.B));

        IReadOnlyList<Pt> outer = room.Loops[0];
        double minX = outer.Min(p => p.X), maxX = outer.Max(p => p.X), minY = outer.Min(p => p.Y), maxY = outer.Max(p => p.Y);
        double step = Math.Max(stepMm, Math.Sqrt((maxX - minX) * (maxY - minY) / MaxSamples));
        var best = new List<(Pt P, double C)>();
        for (double x = minX + step / 2; x < maxX; x += step)
        {
            for (double y = minY + step / 2; y < maxY; y += step)
            {
                var p = new Pt(x, y);
                double c = Clearance(p);
                if (c > 0)
                {
                    best.Add((p, c));
                }
            }
        }

        if (best.Count == 0)
        {
            return new TurningSpaceResult(room.Id, Label(room), room.Level, false, 0, diameterMm, null, step, "No free floor found.");
        }

        // Refine the best few by pattern search down to 0.25 mm
        (Pt P, double C) top = best.OrderByDescending(b => b.C).Take(12).Select(b => Refine(b.P, b.C, step, Clearance)).MaxBy(b => b.C);
        double diameter = Math.Round(2 * top.C, 1);
        bool pass = diameter >= diameterMm - ToleranceMm;
        string? note = room.Obstacles.Any(o => o.IsBoundingBox) ? "Some obstacles are their bounding boxes (their outline wasn't readable), which can only make the space smaller." : null;
        return new TurningSpaceResult(room.Id, Label(room), room.Level, pass, diameter, diameterMm, new Pt(Math.Round(top.P.X, 1), Math.Round(top.P.Y, 1)), step, note);
    }

    private static (Pt P, double C) Refine(Pt start, double clearance, double step, Func<Pt, double> clearanceAt)
    {
        Pt p = start;
        double c = clearance;
        for (double s = step / 2; s >= 0.25; s /= 2)
        {
            bool moved = true;
            while (moved)
            {
                moved = false;
                for (int k = 0; k < 8; k++)
                {
                    double angle = k * Math.PI / 4;
                    var q = new Pt(p.X + s * Math.Cos(angle), p.Y + s * Math.Sin(angle));
                    double cq = clearanceAt(q);
                    if (cq > c + 1e-9)
                    {
                        (p, c, moved) = (q, cq, true);
                    }
                }
            }
        }

        return (p, c);
    }

    public static string Label(RoomGeometry room) => string.IsNullOrWhiteSpace(room.Number) ? room.Name : $"{room.Name} {room.Number}";
}

/// <summary>Which way Revit's door vectors point (assumptions checked in Revit, Step 7): see <see cref="DoorClearanceCheck"/>.</summary>
public static class DoorConvention
{
    /// <summary>
    /// False: the door swings toward its facing orientation, so the facing side is the pull side. Seen in Revit (Step 7,
    /// S7-1 screenshot of three doors with their swing arcs); the first guess, the opposite side, drew the rectangles in
    /// the wrong room.
    /// </summary>
    public const bool PullSideOppositeFacing = false;

    /// <summary>False: the hand orientation points toward the hinge jamb, so the latch is on the other side (same screenshot).</summary>
    public const bool LatchAlongHand = false;
}

public sealed record DoorClearanceResult(long DoorId, string Door, string? Level, bool Pass, string Detail, IReadOnlyList<Pt> Rectangle, long? Room);

/// <summary>
/// The clear floor space on a door's pull side (front approach, ICC A117.1 Table 404.2.4.1): from the wall face, as deep
/// as <see cref="CodeRules.DoorPullDepth"/>, from the hinge jamb to <see cref="CodeRules.DoorLatchClearance"/> past the
/// latch jamb. It must lie inside the room on that side and clear of its obstacles. Pure.
/// </summary>
public static class DoorClearanceCheck
{
    public static DoorClearanceResult Check(DoorGeometry door, IReadOnlyList<RoomGeometry> rooms)
    {
        var facing = new Pt(door.Facing.X, door.Facing.Y);
        Pt pull = DoorConvention.PullSideOppositeFacing ? new Pt(-facing.X, -facing.Y) : facing;
        Pt latch = DoorConvention.LatchAlongHand ? door.Hand : new Pt(-door.Hand.X, -door.Hand.Y);
        long? roomId = DoorConvention.PullSideOppositeFacing ? door.BackRoom : door.FacingRoom;
        double depth = CodeRules.DoorPullDepth.LimitMm, beyond = CodeRules.DoorLatchClearance.LimitMm;
        double face = door.WallThicknessMm / 2;
        Pt At(double along, double out_) => new(door.Location.X + latch.X * along + pull.X * out_, door.Location.Y + latch.Y * along + pull.Y * out_);
        IReadOnlyList<Pt> rectangle = [At(-door.WidthMm / 2, face), At(door.WidthMm / 2 + beyond, face), At(door.WidthMm / 2 + beyond, face + depth), At(-door.WidthMm / 2, face + depth)];
        string name = string.IsNullOrWhiteSpace(door.Mark) ? $"Door {door.Id}" : $"Door {door.Mark}";

        RoomGeometry? room = rooms.FirstOrDefault(r => r.Id == roomId);
        if (room is null)
        {
            return new DoorClearanceResult(door.Id, name, door.Level, true, "Not checked: no room on the pull side (the door opens to outside or an unenclosed space).", rectangle, null);
        }

        // 1 mm inside the rectangle, so walls that only touch it don't count
        IReadOnlyList<Pt> inner = [At(-door.WidthMm / 2 + 1, face + 1), At(door.WidthMm / 2 + beyond - 1, face + 1), At(door.WidthMm / 2 + beyond - 1, face + depth - 1), At(-door.WidthMm / 2 + 1, face + depth - 1)];
        var problems = new List<string>();
        if (!inner.All(p => Plan.InRoom(p, room.Loops)) || room.Loops.SelectMany(Plan.Edges).Any(e => Plan.Edges(inner).Any(f => Plan.SegmentsCross(e.A, e.B, f.A, f.B))))
        {
            problems.Add($"the room's boundary cuts into it ({TurningSpaceCheck.Label(room)})");
        }

        problems.AddRange(room.Obstacles.Where(o => Plan.Overlap(inner, o.Outline)).Select(o => $"{o.Category} \"{o.Name}\" is in it"));
        string size = $"{Length.Show(door.WidthMm + beyond)} wide × {Length.Show(depth)} deep on the pull side";
        return new DoorClearanceResult(door.Id, name, door.Level, problems.Count == 0,
            problems.Count == 0 ? $"Clear: {size}." : $"Not clear: {size}; {string.Join("; ", problems)}.", rectangle, room.Id);
    }
}
