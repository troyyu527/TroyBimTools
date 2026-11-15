using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Services;

/// <summary>
/// What the pane asks Revit to do. Every call runs on Revit's thread through the ExternalEvent queue;
/// the view model only sees this interface, so it is tested with a fake.
/// </summary>
public interface IRevitUiActions
{
    /// <summary>Scans the active document with the rules, in the scope (active view or selection read from Revit).</summary>
    Task<ScanResult> ScanAsync(ScopeKind scope);

    /// <summary>IDs of up to <paramref name="max"/> elements of a category in the active document.</summary>
    Task<IReadOnlyList<long>> GetElementIdsAsync(string builtInCategory, int max);

    /// <summary>
    /// Selects the elements and zooms to them if the active view shows them. Otherwise it opens a view that
    /// does (a plan of their level, else a 3D view) and returns SwitchedView: ask again to zoom there.
    /// </summary>
    Task<LocateResult> LocateAsync(IReadOnlyCollection<long> elementIds);

    /// <summary>Temporarily isolates the elements in the active view.</summary>
    Task<ViewActionResult> IsolateAsync(IReadOnlyCollection<long> elementIds);

    /// <summary>Ends temporary hide/isolate in the active view.</summary>
    Task<ViewActionResult> ResetIsolationAsync();

    /// <summary>Colors each element in the active view by its worst severity, remembering its own overrides.</summary>
    Task<ColorResult> ColorAsync(IReadOnlyDictionary<long, Severity> worstSeverity);

    /// <summary>Puts back the overrides the elements had before Color, in the active view.</summary>
    Task<ColorResult> ClearColorsAsync();

    /// <summary>Raised on Revit's thread with the elements each transaction changed, while live mode is on (F9).</summary>
    event Action<LiveChangeSet>? ElementsChanged;

    /// <summary>Turns live mode on (registers the updater) or off (unregisters it); returns whether it is registered.</summary>
    Task<bool> SetLiveModeAsync(bool on);

    /// <summary>Re-checks the changed elements of a whole-model scan (F9).</summary>
    Task<LiveDelta> RecheckAsync(LiveChangeSet changes);

    /// <summary>
    /// Live mode on an active-view or selection scan: scans the last scan's scope again. A view scan
    /// re-scans that view (even if another view is active now; InvalidOperationException if it no longer
    /// exists); a selection scan re-scans the elements selected then (not the current selection), minus
    /// any deleted since.
    /// </summary>
    Task<ScanResult> RescanLastScopeAsync();
}

/// <summary>Result of a view action; <paramref name="NeededTransaction"/> records what Revit 2025 required.</summary>
public sealed record ViewActionResult(string ViewName, bool NeededTransaction);

/// <summary>What Locate did.</summary>
public enum LocateOutcome
{
    /// <summary>Selected and zoomed in the active view.</summary>
    Shown,

    /// <summary>Selected; Revit is switching to <see cref="LocateResult.ViewName"/>, which shows them.</summary>
    SwitchedView,

    /// <summary>Selected, but no plan or 3D view shows them (e.g. an unplaced room).</summary>
    NotInAnyView,

    /// <summary>None of the elements exists any more (deleted since the scan).</summary>
    NotFound,
}

public sealed record LocateResult(LocateOutcome Outcome, string ViewName, int Found);

/// <summary>How many elements were colored or restored, in which view.</summary>
public sealed record ColorResult(string ViewName, int Elements);
