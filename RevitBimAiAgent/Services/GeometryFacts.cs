using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Models;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// Plan geometry for the turning-space and door-clearance checks (Step 7): room boundary loops at the finish face, the
/// obstacles in each room, doors with their orientation and the rooms on both sides. Millimetres, model coordinates
/// (Revit's internal origin), so results drawn back land where they were measured. Revit's thread only.
/// </summary>
internal static class GeometryFacts
{
    /// <summary>What can stand in a wheelchair's way.</summary>
    private static readonly BuiltInCategory[] ObstacleCategories =
    [
        BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_Casework, BuiltInCategory.OST_Furniture, BuiltInCategory.OST_FurnitureSystems,
        BuiltInCategory.OST_SpecialityEquipment, BuiltInCategory.OST_GenericModel, BuiltInCategory.OST_MechanicalEquipment,
    ];

    private const double ProbeAboveFloorMm = 300;

    public static FactsPage<RoomGeometry> Rooms(UIDocument uiDocument, RoomScopeArgs args)
    {
        Document doc = uiDocument.Document;
        IEnumerable<Element> candidates = new ScopeArgs(args.Scope).Resolved switch
        {
            ScopeArgs.Selection => uiDocument.Selection.GetElementIds().Select(doc.GetElement).OfType<Room>(),
            ScopeArgs.Model => new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType(),
            // A plan view: its level's rooms (the view's own collector leaves rooms out when the view hides them; found in Revit, Step 7)
            _ when uiDocument.ActiveView.GenLevel is { } viewLevel => new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms)
                .WhereElementIsNotElementType().OfType<Room>().Where(r => r.LevelId == viewLevel.Id),
            _ => new FilteredElementCollector(doc, uiDocument.ActiveView.Id).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType(),
        };
        string? level = args.Level is { Length: > 0 } wanted
            ? GridMath.FindLevel(wanted, ModelQuery.LevelRows(doc).ToList()).Name
            : null;
        string[] words = args.Words;
        List<RoomGeometry> rooms = candidates.OfType<Room>()
            .Where(r => r.Area > 0 && (level is null || r.Level?.Name == level))
            .Where(r => words.Any(w => r.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || (r.Number ?? "").Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(r => r.Level?.Elevation).ThenBy(r => r.Number, StringComparer.Ordinal)
            .Select(r => Geometry(doc, r))
            .ToList();
        string scope = new ScopeArgs(args.Scope).Resolved switch
        {
            ScopeArgs.Selection => "selection",
            ScopeArgs.Model => "model",
            _ => $"view: {uiDocument.ActiveView.Name}",
        };
        return new FactsPage<RoomGeometry>($"{scope}{(level is null ? "" : $", level {level}")}, rooms named {string.Join("/", words)}", rooms);
    }

    public static DoorGeometryPage Doors(UIDocument uiDocument, ScopeArgs args)
    {
        Document doc = uiDocument.Document;
        IEnumerable<Element> doors = args.Resolved switch
        {
            ScopeArgs.Selection => uiDocument.Selection.GetElementIds().Select(doc.GetElement).Where(e => e?.Category?.BuiltInCategory == BuiltInCategory.OST_Doors),
            ScopeArgs.Model => new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType(),
            _ => new FilteredElementCollector(doc, uiDocument.ActiveView.Id).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType(),
        };
        var result = new List<DoorGeometry>();
        var rooms = new Dictionary<long, Room>();
        foreach (FamilyInstance door in doors.OfType<FamilyInstance>())
        {
            if (door.Location is not LocationPoint { Point: { } at } || door.Host is not Wall wall)
            {
                continue;
            }

            double width = (door.Symbol?.get_Parameter(BuiltInParameter.DOOR_WIDTH) is { HasValue: true } t ? t
                : door.get_Parameter(BuiltInParameter.DOOR_WIDTH) is { HasValue: true } i ? i
                : door.Symbol?.get_Parameter(BuiltInParameter.FAMILY_WIDTH_PARAM))?.AsDouble() ?? 0;
            XYZ facing = door.FacingOrientation, hand = door.HandOrientation;
            Level? level = doc.GetElement(door.LevelId) as Level;
            double floor = level?.Elevation ?? at.Z;
            Room? RoomAt(double sign)
            {
                XYZ probe = new XYZ(at.X, at.Y, floor + Ft(ProbeAboveFloorMm)) + facing * sign * (wall.Width / 2 + Ft(ProbeAboveFloorMm));
                return doc.GetRoomAtPoint(probe);
            }

            Room? front = RoomAt(1), back = RoomAt(-1);
            foreach (Room room in new[] { front, back }.OfType<Room>())
            {
                rooms[room.Id.Value] = room;
            }

            result.Add(new DoorGeometry(door.Id.Value, $"{door.Symbol?.FamilyName}: {door.Name}",
                door.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() is { Length: > 0 } mark ? mark : null,
                level?.Name, Mm(level?.ProjectElevation ?? 0), P(at), Math.Round(Mm(width), 1), new Pt(facing.X, facing.Y), new Pt(hand.X, hand.Y),
                Math.Round(Mm(wall.Width), 1), front?.Id.Value, back?.Id.Value));
        }

        string scope = args.Resolved switch
        {
            ScopeArgs.Selection => "selection",
            ScopeArgs.Model => "model",
            _ => $"view: {uiDocument.ActiveView.Name}",
        };
        return new DoorGeometryPage(scope, result, rooms.Values.Select(r => Geometry(doc, r)).ToList());
    }

    /// <summary>A room's loops at the finish face (largest first: the outside) and its obstacles.</summary>
    private static RoomGeometry Geometry(Document doc, Room room)
    {
        var options = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish };
        List<IReadOnlyList<Pt>> loops = (room.GetBoundarySegments(options) ?? [])
            .Select(loop => (IReadOnlyList<Pt>)loop.SelectMany(s => s.GetCurve().Tessellate().SkipLast(1)).Select(P).ToList())
            .Where(loop => loop.Count >= 3)
            .OrderByDescending(loop => Math.Abs(Area(loop)))
            .ToList();
        double floor = room.Level?.Elevation ?? 0;
        BoundingBoxXYZ? box = room.get_BoundingBox(null);
        var obstacles = new List<Obstacle>();
        if (box is not null)
        {
            var filter = new BoundingBoxIntersectsFilter(new Outline(box.Min, box.Max));
            foreach (Element e in new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(ObstacleCategories)).WhereElementIsNotElementType().WherePasses(filter))
            {
                XYZ? point = (e.Location as LocationPoint)?.Point ?? (e.get_BoundingBox(null) is { } b ? (b.Min + b.Max) / 2 : null);
                if (point is not null && room.IsPointInRoom(new XYZ(point.X, point.Y, floor + Ft(ProbeAboveFloorMm))))
                {
                    (IReadOnlyList<Pt> outline, bool isBox) = PlanOutline(e);
                    if (outline.Count >= 3)
                    {
                        obstacles.Add(new Obstacle(e.Id.Value, e.Name, e.Category?.Name ?? "", outline, isBox));
                    }
                }
            }
        }

        return new RoomGeometry(room.Id.Value, room.Name.Replace(" " + room.Number, "", StringComparison.Ordinal), room.Number ?? "", room.Level?.Name,
            Mm(room.Level?.ProjectElevation ?? 0), loops, obstacles);
    }

    /// <summary>The convex hull of the element's solid geometry in plan; its bounding box when there is none.</summary>
    private static (IReadOnlyList<Pt> Outline, bool IsBoundingBox) PlanOutline(Element e)
    {
        var points = new List<Pt>();
        void Collect(GeometryElement geometry)
        {
            foreach (GeometryObject o in geometry)
            {
                switch (o)
                {
                    case Solid { Volume: > 0 } solid:
                        foreach (Edge edge in solid.Edges)
                        {
                            points.AddRange(edge.Tessellate().Select(P));
                        }

                        break;
                    case GeometryInstance instance:
                        Collect(instance.GetInstanceGeometry());
                        break;
                }
            }
        }

        if (e.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }) is { } geometry)
        {
            Collect(geometry);
        }

        if (points.Count >= 3 && Hull(points) is { Count: >= 3 } hull)
        {
            return (hull, false);
        }

        return e.get_BoundingBox(null) is { } b
            ? ([P(b.Min), new Pt(Mm(b.Max.X), Mm(b.Min.Y)), P(b.Max), new Pt(Mm(b.Min.X), Mm(b.Max.Y))], true)
            : ([], true);
    }

    /// <summary>Andrew's monotone chain.</summary>
    private static List<Pt> Hull(List<Pt> points)
    {
        List<Pt> p = points.Distinct().OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
        if (p.Count < 3)
        {
            return p;
        }

        static double Cross(Pt o, Pt a, Pt b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<Pt>();
        foreach (IEnumerable<Pt> pass in new[] { p, Enumerable.Reverse(p) })
        {
            int start = hull.Count;
            foreach (Pt q in pass)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], q) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(q);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        return hull;
    }

    private static double Area(IReadOnlyList<Pt> loop) =>
        loop.Select((p, i) => p.X * loop[(i + 1) % loop.Count].Y - loop[(i + 1) % loop.Count].X * p.Y).Sum() / 2;

    private static Pt P(XYZ p) => new(Math.Round(Mm(p.X), 1), Math.Round(Mm(p.Y), 1));

    private static double Mm(double feet) => UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);

    private static double Ft(double mm) => UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);

    /// <summary>The shapes as lines for the result drawing, a little above each level so they show in plan.</summary>
    public static List<PreviewLine> Lines(IReadOnlyList<CheckShape> shapes) =>
        shapes.SelectMany(s => s.Points.Select((p, i) => new PreviewLine(
            [p.X, p.Y, s.ElevationMm + 10], [s.Points[(i + 1) % s.Points.Count].X, s.Points[(i + 1) % s.Points.Count].Y, s.ElevationMm + 10], s.Pass))).ToList();
}
