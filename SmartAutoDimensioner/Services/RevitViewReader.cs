using Autodesk.Revit.DB;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Reads a view for the tool: its kind, scale and the targets visible in it (F1, F2, F9), and a plain
/// snapshot of a plan's grids, walls, columns, doors, windows and beams in millimetres for the planner.
/// </summary>
public sealed class RevitViewReader
{
    private const double MmPerFoot = 304.8;

    public ViewSummary Summarize(Document doc, View view)
    {
        string type = view.ViewType.ToString();
        if (!ViewSummary.IsPlanType(type))
        {
            return new ViewSummary(view.Name, type, view.Scale, 0, 0, 0, 0);
        }

        int Count(BuiltInCategory category) =>
            new FilteredElementCollector(doc, view.Id).OfCategory(category).WhereElementIsNotElementType().GetElementCount();

        return new ViewSummary(view.Name, type, view.Scale,
            Count(BuiltInCategory.OST_Grids), Count(BuiltInCategory.OST_StructuralColumns),
            Count(BuiltInCategory.OST_Doors), Count(BuiltInCategory.OST_Windows),
            Count(BuiltInCategory.OST_Walls), Count(BuiltInCategory.OST_StructuralFraming));
    }

    /// <summary>Everything the planner needs from a plan view, as plain data (positions in mm, model XY).</summary>
    public PlanSnapshot ReadPlan(Document doc, ViewPlan view)
    {
        var grids = new List<GridInfo>();
        foreach (Grid grid in Visible<Grid>(doc, view, BuiltInCategory.OST_Grids))
        {
            // The grid's ends as drawn in this view (bubbles moved in the view change them), else its model extents.
            Curve curve = grid.GetCurvesInView(DatumExtentType.ViewSpecific, view).FirstOrDefault() ?? grid.Curve;
            grids.Add(new GridInfo(grid.Id.Value, grid.Name, Pt(curve.GetEndPoint(0)), Pt(curve.GetEndPoint(1)), curve is not Line));
        }

        var walls = new List<WallInfo>();
        foreach (Wall wall in Visible<Wall>(doc, view, BuiltInCategory.OST_Walls))
        {
            // the wall's true centerline, not its location line (which may be on a face)
            if (wall.Location is LocationCurve { Curve: Line } && WallCenterline.Of(wall) is { } line)
            {
                walls.Add(new WallInfo(wall.Id.Value, wall.WallType.Name, Pt(line.GetEndPoint(0)), Pt(line.GetEndPoint(1)), Mm(wall.Width)));
            }
        }

        List<InstanceInfo> Instances(BuiltInCategory category) => Visible<FamilyInstance>(doc, view, category)
            .Where(fi => fi.Location is LocationPoint)
            .Select(fi => new InstanceInfo(
                fi.Id.Value,
                fi.Symbol.FamilyName,
                fi.Symbol.Name,
                Pt(((LocationPoint)fi.Location).Point),
                Pt(fi.FacingOrientation),
                Pt(fi.HandOrientation),
                fi.Host?.Id.Value,
                ReferenceCounts(fi)))
            .ToList();

        // Beams: the midpoint and ends of their axis (the location line)
        var framing = Visible<FamilyInstance>(doc, view, BuiltInCategory.OST_StructuralFraming)
            .Where(fi => fi.Location is LocationCurve { Curve: Line })
            .Select(fi =>
            {
                var axis = (Line)((LocationCurve)fi.Location).Curve;
                return new InstanceInfo(fi.Id.Value, fi.Symbol.FamilyName, fi.Symbol.Name, Pt(axis.Evaluate(0.5, true)), Pt(fi.FacingOrientation),
                    Pt(fi.HandOrientation), null, ReferenceCounts(fi), Pt(axis.GetEndPoint(0)), Pt(axis.GetEndPoint(1)));
            })
            .ToList();

        return new PlanSnapshot(
            view.Name,
            view.ViewType.ToString(),
            view.Scale,
            view.GenLevel is { } level ? Mm(level.Elevation) : 0,
            Pt(view.RightDirection),
            Pt(view.UpDirection),
            view.CropBoxActive ? CropBox(view) : null,
            grids,
            walls,
            Instances(BuiltInCategory.OST_StructuralColumns),
            Instances(BuiltInCategory.OST_Doors),
            Instances(BuiltInCategory.OST_Windows),
            framing);
    }

    /// <summary>How many references of each type the instance has (the planner needs CenterLeftRight / CenterFrontBack).</summary>
    public static IReadOnlyDictionary<string, int> ReferenceCounts(FamilyInstance instance)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (FamilyInstanceReferenceType type in Enum.GetValues<FamilyInstanceReferenceType>())
        {
            int count = instance.GetReferences(type).Count;
            if (count > 0)
            {
                counts[type.ToString()] = count;
            }
        }

        return counts;
    }

    private static IEnumerable<T> Visible<T>(Document doc, View view, BuiltInCategory category) where T : Element =>
        new FilteredElementCollector(doc, view.Id).OfCategory(category).WhereElementIsNotElementType().OfType<T>();

    private static Box2 CropBox(View view)
    {
        BoundingBoxXYZ box = view.CropBox;
        XYZ a = box.Transform.OfPoint(box.Min);
        XYZ b = box.Transform.OfPoint(box.Max);
        return new Box2(Mm(Math.Min(a.X, b.X)), Mm(Math.Min(a.Y, b.Y)), Mm(Math.Max(a.X, b.X)), Mm(Math.Max(a.Y, b.Y)));
    }

    private static Pt2 Pt(XYZ p) => new(Mm(p.X), Mm(p.Y));

    private static double Mm(double feet) => Math.Round(feet * MmPerFoot, 3);
}
