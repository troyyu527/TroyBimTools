using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>Pick mode (F11): only grids, walls, structural columns, doors and windows can be picked.</summary>
public sealed class TargetSelectionFilter : ISelectionFilter
{
    public bool AllowElement(Element elem) =>
        elem.Category is { } category && PickRules.IsTarget(((BuiltInCategory)category.Id.Value).ToString());

    public bool AllowReference(Reference reference, XYZ position) => false;
}
