using Autodesk.Revit.DB;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Turns the planner's references (element id + kind) into Revit references: a grid itself, a family
/// instance's center plane (proven in Step 1, S1-5), or a wall's centerline from its geometry.
/// </summary>
public sealed class ReferenceFinder
{
    /// <summary>The Revit reference, or the reason there is none.</summary>
    public (Reference? Reference, string? Problem) Find(Document doc, View view, RefKey key)
    {
        Element? element = doc.GetElement(new ElementId(key.ElementId));
        if (element is null)
        {
            return (null, $"element {key.ElementId} no longer exists");
        }

        return key.Kind switch
        {
            RefKind.Grid when element is Grid grid => (new Reference(grid), null),
            RefKind.CenterLeftRight when element is FamilyInstance fi => Center(fi, FamilyInstanceReferenceType.CenterLeftRight),
            RefKind.CenterFrontBack when element is FamilyInstance fi => Center(fi, FamilyInstanceReferenceType.CenterFrontBack),
            RefKind.WallCenter when element is Wall wall => WallCenter(wall, view) is { } r ? (r, null) : (null, "the wall has no centerline reference"),
            _ => (null, $"element {key.ElementId} is not a {key.Kind} reference"),
        };
    }

    /// <summary>
    /// The wall's centerline: Revit puts the location line in the wall's geometry as a hidden curve with a
    /// reference when non-visible objects are asked for. The curve that lies on the location line is used.
    /// </summary>
    public static Reference? WallCenter(Wall wall, View view)
    {
        if (wall.Location is not LocationCurve { Curve: Line location })
        {
            return null;
        }

        var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
        XYZ d = location.Direction;
        foreach (Line line in Lines(wall.get_Geometry(options)))
        {
            if (line.Reference is null || Math.Abs(line.Direction.DotProduct(d)) < Math.Cos(0.5 * Math.PI / 180))
            {
                continue;
            }

            XYZ p = line.GetEndPoint(0);
            XYZ flat = new(p.X, p.Y, location.GetEndPoint(0).Z);
            Line unbound = Line.CreateUnbound(location.GetEndPoint(0), d);
            if (unbound.Distance(flat) * 304.8 < 1)
            {
                return line.Reference;
            }
        }

        return null;
    }

    private static IEnumerable<Line> Lines(GeometryElement? geometry)
    {
        foreach (GeometryObject obj in geometry ?? Enumerable.Empty<GeometryObject>())
        {
            if (obj is Line line)
            {
                yield return line;
            }
            else if (obj is GeometryInstance instance)
            {
                foreach (Line l in Lines(instance.GetInstanceGeometry()))
                {
                    yield return l;
                }
            }
        }
    }

    private static (Reference?, string?) Center(FamilyInstance instance, FamilyInstanceReferenceType type) =>
        instance.GetReferences(type).FirstOrDefault() is { } reference
            ? (reference, null)
            : (null, $"{instance.Symbol.FamilyName} has no {type} reference");
}
