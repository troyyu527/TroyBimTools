namespace ModelHealthChecker.Engine.Models;

/// <summary>What a scan looks at (F3).</summary>
public enum ScopeKind
{
    Model,
    ActiveView,
    Selection,
}

/// <summary>The scope of one scan, with the view or the selected element ids it needs.</summary>
public sealed record ScanScope(ScopeKind Kind, long? ViewId = null, string? ViewName = null, IReadOnlyList<long>? SelectedIds = null)
{
    public static ScanScope WholeModel { get; } = new(ScopeKind.Model);

    public static ScanScope View(long viewId, string viewName) => new(ScopeKind.ActiveView, viewId, viewName);

    public static ScanScope Selection(IReadOnlyList<long> ids) => new(ScopeKind.Selection, SelectedIds: ids);

    /// <summary>How the scope is written in a ScanResult: "model", "view: Level 1" or "selection (3)".</summary>
    public string Label => Kind switch
    {
        ScopeKind.ActiveView => $"view: {ViewName}",
        ScopeKind.Selection => $"selection ({SelectedIds?.Count ?? 0})",
        _ => "model",
    };
}
