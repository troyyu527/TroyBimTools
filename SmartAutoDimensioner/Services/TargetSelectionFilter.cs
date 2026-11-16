using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>Pick mode (F11): only elements of the ticked targets can be picked.</summary>
public sealed class TargetSelectionFilter : ISelectionFilter
{
    private readonly DimensionTargets _targets;

    public TargetSelectionFilter(DimensionTargets targets) => _targets = targets;

    public bool AllowElement(Element elem) =>
        elem.Category is { } category && PickRules.IsTarget(((BuiltInCategory)category.Id.Value).ToString(), _targets);

    public bool AllowReference(Reference reference, XYZ position) => false;
}
