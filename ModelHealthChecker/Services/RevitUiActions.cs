using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ModelHealthChecker.Engine.Models;
using ModelHealthChecker.Engine.Services;
using TroyBimTools.Common;

namespace ModelHealthChecker.Services;

/// <summary>Revit implementation of the pane's actions, run through Common's RevitRequestHandler.</summary>
public sealed class RevitUiActions : IRevitUiActions
{
    private readonly RevitRequestHandler _requests;
    private readonly FileLog _log;
    private readonly ScanService _scanner;
    private readonly RuleStore _rules;
    private readonly string _defaultRulesPath;
    private readonly ViewColorizer _colorizer = new();

    public RevitUiActions(RevitRequestHandler requests, FileLog log, ScanService scanner, RuleStore rules, string defaultRulesPath)
    {
        _requests = requests;
        _log = log;
        _scanner = scanner;
        _rules = rules;
        _defaultRulesPath = defaultRulesPath;
        _updater = new LiveCheckUpdater(new AddInId(AddInGuid));
        _updater.Changed += changes => ElementsChanged?.Invoke(changes);
    }

    /// <summary>The add-in's id from ModelHealthChecker.addin (the updater is registered under it).</summary>
    internal static readonly Guid AddInGuid = new("f1e25f5d-7466-497b-b1a3-bf9860178288");

    private readonly LiveCheckUpdater _updater;

    public Task<ScanResult> ScanAsync(ScopeKind scope) =>
        _requests.Enqueue(app =>
        {
            UIDocument uiDoc = ActiveUiDocument(app);
            ScanScope scanScope = scope switch
            {
                ScopeKind.ActiveView => ScanScope.View(uiDoc.ActiveView.Id.Value, uiDoc.ActiveView.Name),
                ScopeKind.Selection => ScanScope.Selection(uiDoc.Selection.GetElementIds().Select(id => id.Value).ToList()),
                _ => ScanScope.WholeModel,
            };
            ScanResult result = _scanner.Scan(uiDoc.Document, _rules.Load(_defaultRulesPath), scanScope);
            _lastScope = scanScope;
            _log.Info($"Scan {result.Scope}: {result.Issues.Count} issues, score {result.Score}, {result.DurationMs} ms");
            return result;
        });

    /// <summary>The scope of the last scan, so live mode keeps checking that view or those elements.</summary>
    private ScanScope? _lastScope;

    public Task<ScanResult> RescanLastScopeAsync() =>
        _requests.Enqueue(app =>
        {
            Document doc = ActiveDocument(app);
            ScanScope scope;
            switch (_lastScope)
            {
                case { Kind: ScopeKind.ActiveView, ViewId: { } viewId } view:
                    if (doc.GetElement(new ElementId(viewId)) is not View)
                    {
                        throw new InvalidOperationException($"The scanned view \"{view.ViewName}\" no longer exists.");
                    }

                    scope = view;
                    break;
                case { Kind: ScopeKind.Selection } selection:
                    // The elements selected at scan time, minus the deleted ones (a collector refuses missing ids).
                    _lastScope = scope = ScanScope.Selection((selection.SelectedIds ?? Array.Empty<long>())
                        .Where(id => doc.GetElement(new ElementId(id)) is not null).ToList());
                    break;
                default:
                    throw new InvalidOperationException("The last scan was not an active-view or selection scan.");
            }

            ScanResult result = _scanner.Scan(doc, _rules.Load(_defaultRulesPath), scope);
            _log.Info($"Live re-scan {result.Scope}: {result.Issues.Count} issues, {result.DurationMs} ms; " +
                      $"updater {_updater.LastExecuteMicroseconds:0} µs");
            return result;
        });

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

    public Task<LocateResult> LocateAsync(IReadOnlyCollection<long> elementIds) =>
        _requests.Enqueue(app =>
        {
            UIDocument uiDoc = ActiveUiDocument(app);
            Document doc = uiDoc.Document;
            List<ElementId> ids = ToIds(elementIds).Where(id => doc.GetElement(id) is not null).ToList();
            if (ids.Count == 0)
            {
                return new LocateResult(LocateOutcome.NotFound, uiDoc.ActiveView.Name, 0);
            }

            uiDoc.Selection.SetElementIds(ids);
            if (ViewColorizer.VisibleIds(uiDoc.ActiveView, elementIds).Count > 0)
            {
                // Shown in this view, so Revit zooms without asking (Step 1 finding: it asks otherwise).
                uiDoc.ShowElements(ids);
                return new LocateResult(LocateOutcome.Shown, uiDoc.ActiveView.Name, ids.Count);
            }

            View? other = ViewShowing(doc, ids, elementIds);
            if (other is null)
            {
                return new LocateResult(LocateOutcome.NotInAnyView, uiDoc.ActiveView.Name, ids.Count);
            }

            uiDoc.RequestViewChange(other); // Revit switches after this request returns; the pane asks again.
            _log.Info($"Locate: switching to \"{other.Name}\" for {ids.Count} element(s)");
            return new LocateResult(LocateOutcome.SwitchedView, other.Name, ids.Count);
        });

    public Task<ViewActionResult> IsolateAsync(IReadOnlyCollection<long> elementIds) =>
        _requests.Enqueue(app =>
        {
            View view = ActiveUiDocument(app).ActiveView;
            List<ElementId> ids = ToIds(elementIds).Where(id => view.Document.GetElement(id) is not null).ToList();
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

    public Task<ColorResult> ColorAsync(IReadOnlyDictionary<long, Severity> worstSeverity) =>
        _requests.Enqueue(app =>
        {
            View view = ActiveUiDocument(app).ActiveView;
            int count = _colorizer.Apply(view, worstSeverity);
            _log.Info($"Colored {count} element(s) in \"{view.Name}\"");
            return new ColorResult(view.Name, count);
        });

    public Task<ColorResult> ClearColorsAsync() =>
        _requests.Enqueue(app =>
        {
            View view = ActiveUiDocument(app).ActiveView;
            int count = _colorizer.Clear(view);
            _log.Info($"Restored {count} element override(s) in \"{view.Name}\"");
            return new ColorResult(view.Name, count);
        });

    public event Action<LiveChangeSet>? ElementsChanged;

    public Task<bool> SetLiveModeAsync(bool on) =>
        _requests.Enqueue(app =>
        {
            if (on)
            {
                IReadOnlyList<BuiltInCategory> categories = ScanService.CategoriesFor(_rules.Load(_defaultRulesPath).RuleSet, new List<RuleProblem>());
                _updater.Register(categories);
            }
            else
            {
                _updater.Unregister();
            }

            _log.Info($"Live mode {(on ? "on" : "off")}; updater registered: {_updater.IsRegistered}");
            return _updater.IsRegistered;
        });

    public Task<LiveDelta> RecheckAsync(LiveChangeSet changes) =>
        _requests.Enqueue(app =>
        {
            LiveDelta delta = _scanner.Recheck(ActiveDocument(app), _rules.Load(_defaultRulesPath), changes);
            _log.Info($"Live re-check: {delta.Rechecked.Count} element(s), {delta.Deleted.Count} deleted, {delta.DurationMs} ms; " +
                      $"updater {_updater.LastExecuteMicroseconds:0} µs");
            return delta;
        });

    /// <summary>Unregisters the live updater; called when Revit shuts down (an API context).</summary>
    public void StopLive() => _updater.Unregister();

    /// <summary>The updater's cost of the last edit, in microseconds (N4).</summary>
    internal double LastUpdaterMicroseconds => _updater.LastExecuteMicroseconds;

    /// <summary>
    /// A view that shows the elements: a floor plan of the first element's level, else any 3D view. Views
    /// that aren't templates and can be opened only.
    /// </summary>
    private static View? ViewShowing(Document doc, IReadOnlyList<ElementId> ids, IReadOnlyCollection<long> rawIds)
    {
        ElementId levelId = doc.GetElement(ids[0]).LevelId;
        IEnumerable<View> plans = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
            .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan && v.GenLevel?.Id == levelId);
        IEnumerable<View> threeD = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>()
            .Where(v => !v.IsTemplate && !v.IsPerspective);
        return plans.Concat(threeD).FirstOrDefault(v => ViewColorizer.VisibleIds(v, rawIds).Count > 0);
    }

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
