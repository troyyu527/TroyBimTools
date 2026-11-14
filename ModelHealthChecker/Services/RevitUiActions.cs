using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace ModelHealthChecker.Services;

/// <summary>Revit implementation of the pane's actions, run through Common's RevitRequestHandler.</summary>
public sealed class RevitUiActions : IRevitUiActions
{
    private readonly RevitRequestHandler _requests;
    private readonly FileLog _log;

    public RevitUiActions(RevitRequestHandler requests, FileLog log)
    {
        _requests = requests;
        _log = log;
    }

    public Task<IReadOnlyList<long>> GetElementIdsAsync(string builtInCategory, int max) =>
        _requests.Enqueue<IReadOnlyList<long>>(app =>
        {
            var category = Enum.Parse<BuiltInCategory>(builtInCategory);
            return new FilteredElementCollector(ActiveDocument(app))
                .OfCategory(category)
                .WhereElementIsNotElementType()
                .ToElementIds()
                .Take(max)
                .Select(id => id.Value)
                .ToList();
        });

    public Task LocateAsync(IReadOnlyCollection<long> elementIds) =>
        _requests.Enqueue(app =>
        {
            UIDocument uiDoc = ActiveUiDocument(app);
            List<ElementId> ids = ToIds(elementIds);
            uiDoc.Selection.SetElementIds(ids);
            uiDoc.ShowElements(ids);
            return true;
        });

    public Task<ViewActionResult> IsolateAsync(IReadOnlyCollection<long> elementIds) =>
        _requests.Enqueue(app =>
        {
            View view = ActiveUiDocument(app).ActiveView;
            List<ElementId> ids = ToIds(elementIds);
            bool neededTransaction = RunViewChange(view, "Isolate issues", () => view.IsolateElementsTemporary(ids));
            return new ViewActionResult(view.Name, neededTransaction);
        });

    public Task<ViewActionResult> ResetIsolationAsync() =>
        _requests.Enqueue(app =>
        {
            View view = ActiveUiDocument(app).ActiveView;
            bool neededTransaction = RunViewChange(view, "Reset isolation",
                () => view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate));
            return new ViewActionResult(view.Name, neededTransaction);
        });

    /// <summary>
    /// Temporary hide/isolate changes the view, so Revit 2025 requires a transaction (proved in the
    /// Step 1 Viewer run, S1-4).
    /// </summary>
    private bool RunViewChange(View view, string name, Action change)
    {
        using var transaction = new Transaction(view.Document, name);
        transaction.Start();
        change();
        transaction.Commit();
        _log.Info($"{name} in view \"{view.Name}\"");
        return true;
    }

    private static UIDocument ActiveUiDocument(UIApplication app) =>
        app.ActiveUIDocument ?? throw new InvalidOperationException("No model is open.");

    private static Document ActiveDocument(UIApplication app) => ActiveUiDocument(app).Document;

    private static List<ElementId> ToIds(IEnumerable<long> ids) => ids.Select(id => new ElementId(id)).ToList();
}
