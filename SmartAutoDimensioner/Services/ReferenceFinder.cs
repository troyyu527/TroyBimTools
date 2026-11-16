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
    /// The wall's centerline reference. When non-visible objects are asked for, Revit puts hidden curves and
    /// planes with references in the wall's geometry: a curve on the location line (when that is the wall
    /// centerline), and planes for its centerline and faces. The hidden curve or vertical plane that lies on
    /// the wall's true centerline (<see cref="WallCenterline"/>) is used, so a wall whose location line is on
    /// a face is measured at its center too.
    /// </summary>
    public static Reference? WallCenter(Wall wall, View view)
    {
        if (WallCenterline.Of(wall) is not { } center)
        {
            return null;
        }

        var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
        XYZ d = center.Direction;
        XYZ o = center.GetEndPoint(0);
        Line unbound = Line.CreateUnbound(o, d);
        double cos = Math.Cos(0.5 * Math.PI / 180);
        Reference? plane = null;
        foreach (GeometryObject obj in Objects(wall.get_Geometry(options)))
        {
            if (obj is Line { Reference: not null } line && Math.Abs(line.Direction.DotProduct(d)) >= cos)
            {
                XYZ p = line.GetEndPoint(0);
                if (unbound.Distance(new XYZ(p.X, p.Y, o.Z)) * 304.8 < 1)
                {
                    return line.Reference;
                }
            }
            else if (obj is Solid solid && plane is null)
            {
                foreach (Face face in solid.Faces)
                {
                    if (face is PlanarFace { Reference: not null } f && Math.Abs(f.FaceNormal.DotProduct(wall.Orientation)) >= cos
                        && Math.Abs((f.Origin - o).DotProduct(f.FaceNormal)) * 304.8 < 1)
                    {
                        plane = f.Reference;
                        break;
                    }
                }
            }
        }

        return plane;
    }

    private static IEnumerable<GeometryObject> Objects(GeometryElement? geometry)
    {
        foreach (GeometryObject obj in geometry ?? Enumerable.Empty<GeometryObject>())
        {
            if (obj is GeometryInstance instance)
            {
                foreach (GeometryObject inner in Objects(instance.GetInstanceGeometry()))
                {
                    yield return inner;
                }
            }
            else
            {
                yield return obj;
            }
        }
    }

    private static (Reference?, string?) Center(FamilyInstance instance, FamilyInstanceReferenceType type) =>
        instance.GetReferences(type).FirstOrDefault() is { } reference
            ? (reference, null)
            : (null, $"{instance.Symbol.FamilyName} has no {type} reference");
}
