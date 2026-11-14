namespace ModelHealthChecker.Services;

/// <summary>
/// What the pane asks Revit to do. Every call runs on Revit's thread through the ExternalEvent queue;
/// the view model only sees this interface, so it is tested with a fake.
/// </summary>
public interface IRevitUiActions
{
    /// <summary>IDs of up to <paramref name="max"/> elements of a category in the active document.</summary>
    Task<IReadOnlyList<long>> GetElementIdsAsync(string builtInCategory, int max);

    /// <summary>Selects the elements and zooms the active view to them.</summary>
    Task LocateAsync(IReadOnlyCollection<long> elementIds);

    /// <summary>Temporarily isolates the elements in the active view.</summary>
    Task<ViewActionResult> IsolateAsync(IReadOnlyCollection<long> elementIds);

    /// <summary>Ends temporary hide/isolate in the active view.</summary>
    Task<ViewActionResult> ResetIsolationAsync();
}

/// <summary>Result of a view action; <paramref name="NeededTransaction"/> records what Revit 2025 required.</summary>
public sealed record ViewActionResult(string ViewName, bool NeededTransaction);
