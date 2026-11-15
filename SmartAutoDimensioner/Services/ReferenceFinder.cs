using Autodesk.Revit.DB;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Turns the planner's references (element id + kind) into Revit references: a grid itself, a family
/// instance's center plane (proven in Step 1, S1-5), or a wall's end face from its geometry (Step 5).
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
            RefKind.WallStart when element is Wall wall => End(WallEnds(wall, view).Start, "start"),
            RefKind.WallEnd when element is Wall wall => End(WallEnds(wall, view).End, "end"),
            _ => (null, $"element {key.ElementId} is not a {key.Kind} reference"),
        };
    }

    /// <summary>A wall end face: its reference and its position in mm along the location line from its start.</summary>
    public readonly record struct WallEnd(Reference Reference, double At);

    /// <summary>
    /// The wall's end faces as seen in the view: of the planar faces whose normal runs along the wall, the one
    /// furthest back facing backwards is the start face, the one furthest forward facing forwards the end face.
    /// (Opening jambs also face along the wall, but always lie between the two.) A mitered end has no such face.
    /// </summary>
    public static (WallEnd? Start, WallEnd? End) WallEnds(Wall wall, View view)
    {
        if (wall.Location is not LocationCurve { Curve: Line line })
        {
            return (null, null);
        }

        XYZ start = line.GetEndPoint(0);
        XYZ d = line.Direction.Normalize();
        WallEnd? first = null, last = null;
        var options = new Options { ComputeReferences = true, View = view };
        foreach (PlanarFace face in Solids(wall.get_Geometry(options)).SelectMany(s => s.Faces.OfType<PlanarFace>()))
        {
            double along = face.FaceNormal.DotProduct(d);
            if (face.Reference is null || Math.Abs(along) < Math.Cos(0.5 * Math.PI / 180))
            {
                continue;
            }

            double at = (face.Origin - start).DotProduct(d) * 304.8;
            if (along < 0 && (first is null || at < first.Value.At))
            {
                first = new WallEnd(face.Reference, Math.Round(at, 3));
            }
            else if (along > 0 && (last is null || at > last.Value.At))
            {
                last = new WallEnd(face.Reference, Math.Round(at, 3));
            }
        }

        return (first, last);
    }

    private static IEnumerable<Solid> Solids(GeometryElement? geometry)
    {
        foreach (GeometryObject obj in geometry ?? Enumerable.Empty<GeometryObject>())
        {
            if (obj is Solid { Volume: > 0 } solid)
            {
                yield return solid;
            }
            else if (obj is GeometryInstance instance)
            {
                foreach (Solid s in Solids(instance.GetInstanceGeometry()))
                {
                    yield return s;
                }
            }
        }
    }

    private static (Reference?, string?) End(WallEnd? end, string which) =>
        end is { } e ? (e.Reference, null) : (null, $"the wall has no {which} face");

    private static (Reference?, string?) Center(FamilyInstance instance, FamilyInstanceReferenceType type) =>
        instance.GetReferences(type).FirstOrDefault() is { } reference
            ? (reference, null)
            : (null, $"{instance.Symbol.FamilyName} has no {type} reference");
}
