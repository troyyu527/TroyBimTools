using Autodesk.Revit.DB;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Turns the planner's references (element id + kind) into Revit references: a grid itself, or a family
/// instance's center plane (proven in Step 1, S1-5). Wall-end references follow in Step 5.
/// </summary>
public sealed class ReferenceFinder
{
    /// <summary>The Revit reference, or the reason there is none.</summary>
    public (Reference? Reference, string? Problem) Find(Document doc, RefKey key)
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
            RefKind.WallStart or RefKind.WallEnd => (null, "wall-end references are not supported yet"),
            _ => (null, $"element {key.ElementId} is not a {key.Kind} reference"),
        };
    }

    private static (Reference?, string?) Center(FamilyInstance instance, FamilyInstanceReferenceType type) =>
        instance.GetReferences(type).FirstOrDefault() is { } reference
            ? (reference, null)
            : (null, $"{instance.Symbol.FamilyName} has no {type} reference");
}
