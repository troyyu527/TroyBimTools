using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// What the agent may do to the view without changing the model: select, zoom, isolate temporarily and undo the
/// isolation. Runs on Revit's thread only; problems meant for the user are <see cref="InvalidOperationException"/>s.
/// </summary>
public static class ViewActions
{
    public static ViewActionResult Select(UIDocument uiDocument, long[] ids)
    {
        (List<ElementId> found, List<long> missing) = Resolve(uiDocument.Document, ids);
        uiDocument.Selection.SetElementIds(found);
        return new ViewActionResult(uiDocument.ActiveView.Name, found.Count, missing);
    }

    /// <summary>Zooms the active view to the elements' extent there (a tenth more on each side). No dialogs.</summary>
    public static ViewActionResult ZoomTo(UIDocument uiDocument, long[] ids)
    {
        View view = uiDocument.ActiveView;
        (List<ElementId> found, List<long> missing) = Resolve(uiDocument.Document, ids);
        BoundingBoxXYZ? extent = null;
        foreach (ElementId id in found.ToList())
        {
            BoundingBoxXYZ? box = uiDocument.Document.GetElement(id).get_BoundingBox(view);
            if (box is null)
            {
                found.Remove(id);
                missing.Add(id.Value);
                continue;
            }

            extent = extent is null ? box : Union(extent, box);
        }

        if (extent is null)
        {
            throw new InvalidOperationException($"None of these elements is in the active view \"{view.Name}\".");
        }

        UIView uiView = uiDocument.GetOpenUIViews().FirstOrDefault(v => v.ViewId == view.Id)
            ?? throw new InvalidOperationException($"The view \"{view.Name}\" isn't open.");
        XYZ margin = (extent.Max - extent.Min) * 0.1 + new XYZ(1, 1, 1);
        uiView.ZoomAndCenterRectangle(extent.Min - margin, extent.Max + margin);
        return new ViewActionResult(view.Name, found.Count, missing, missing.Count > 0 ? "Elements not in this view were left out." : null);
    }

    /// <summary>Temporary Hide/Isolate on the active view (not saved with the model; Reset Temporary Hide/Isolate undoes it).</summary>
    public static ViewActionResult Isolate(UIDocument uiDocument, long[] ids)
    {
        View view = CanIsolate(uiDocument.ActiveView);
        (List<ElementId> found, List<long> missing) = Resolve(uiDocument.Document, ids);
        if (found.Count == 0)
        {
            throw new InvalidOperationException("None of these ids is an element of this model.");
        }

        InTransactionIfNeeded(uiDocument.Document, "Isolate elements", () => view.IsolateElementsTemporary(found));
        return new ViewActionResult(view.Name, found.Count, missing);
    }

    public static ViewActionResult ResetIsolation(UIDocument uiDocument)
    {
        View view = CanIsolate(uiDocument.ActiveView);
        bool was = view.IsInTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
        InTransactionIfNeeded(uiDocument.Document, "Reset isolation", () => view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate));
        return new ViewActionResult(view.Name, 0, [], was ? null : "Nothing was isolated in this view.");
    }

    private static View CanIsolate(View view) => view.CanUseTemporaryVisibilityModes()
        ? view
        : throw new InvalidOperationException($"The active view \"{view.Name}\" ({view.ViewType}) can't hide or isolate elements. Open a plan, section or 3D view.");

    /// <summary>Temporary view modes are outside the model, but some Revit versions still ask for a transaction.</summary>
    private static void InTransactionIfNeeded(Document doc, string name, Action action)
    {
        try
        {
            action();
        }
        catch (Autodesk.Revit.Exceptions.ModificationOutsideTransactionException)
        {
            using var transaction = new Transaction(doc, name);
            transaction.Start();
            action();
            transaction.Commit();
        }
    }

    private static (List<ElementId> Found, List<long> Missing) Resolve(Document doc, long[]? ids)
    {
        if (ids is null || ids.Length == 0)
        {
            throw new InvalidOperationException("Give the ids of the elements.");
        }

        var found = new List<ElementId>();
        var missing = new List<long>();
        foreach (long id in ids.Distinct())
        {
            var elementId = new ElementId(id);
            if (doc.GetElement(elementId) is { } element && element is not ElementType)
            {
                found.Add(elementId);
            }
            else
            {
                missing.Add(id);
            }
        }

        return (found, missing);
    }

    private static BoundingBoxXYZ Union(BoundingBoxXYZ a, BoundingBoxXYZ b) => new()
    {
        Min = new XYZ(Math.Min(a.Min.X, b.Min.X), Math.Min(a.Min.Y, b.Min.Y), Math.Min(a.Min.Z, b.Min.Z)),
        Max = new XYZ(Math.Max(a.Max.X, b.Max.X), Math.Max(a.Max.Y, b.Max.Y), Math.Max(a.Max.Z, b.Max.Z)),
    };
}
