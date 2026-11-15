namespace ParameterSyncPro.Models;

/// <summary>
/// What Execute sync will write (F5, F6): one target per element (instance parameters) or per type (type
/// parameters, once however many instances share it), each with its new values in display units.
/// Built only from ticked Update rows, so invalid, read-only, missing and conflicting rows never get in.
/// </summary>
public sealed record SyncPlan(IReadOnlyList<SyncTarget> Targets)
{
    public int ValueCount => Targets.Sum(t => t.Values.Count);

    public static SyncPlan From(IEnumerable<DiffRow> rows)
    {
        var targets = rows.Where(r => r.Status == DiffStatus.Update && r.Parameter is not null && r.NewValue is not null)
            .GroupBy(r => r.Parameter!.IsType ? $"type:{r.TypeId}" : $"element:{r.UniqueId}")
            .Select(g =>
            {
                DiffRow first = g.First();
                bool isType = first.Parameter!.IsType;
                var values = g.GroupBy(r => r.Parameter!.Key)
                    .Select(v => new SyncValue(v.First().Parameter!, v.First().NewValue!, v.First().Current)).ToList();
                string label = isType ? $"Type {first.FamilyName}: {first.TypeName} ({first.Instances} instance(s))" : $"Element {first.ElementId}";
                return new SyncTarget(label, isType ? null : first.UniqueId, isType ? first.TypeId : null, values);
            })
            .ToList();
        return new SyncPlan(targets);
    }
}

/// <summary>An element (by UniqueId) or a type (by id) and the values to set on it.</summary>
public sealed record SyncTarget(string Label, string? UniqueId, long? TypeId, IReadOnlyList<SyncValue> Values);

/// <summary>
/// One parameter's new value (a number in the display unit the export used, or text, or "Yes"/"No"), and the
/// value the preview showed as current. If the model no longer has <paramref name="Expected"/> when the sync
/// runs (someone edited it after the import), the change is not written. Null skips that check.
/// </summary>
public sealed record SyncValue(ParameterInfo Parameter, CellValue Value, CellValue? Expected = null);

/// <summary>What happened (F6): values written, targets that failed and why, Revit warnings dismissed.</summary>
public sealed record SyncResult(int UpdatedValues, int UpdatedTargets, IReadOnlyList<SyncFailure> Failures, int WarningsDismissed, long DurationMs)
{
    /// <summary>How it was applied and where the time went (for the log): "one transaction: set 40 ms, commit 900 ms".</summary>
    public string Detail { get; init; } = "";

    /// <summary>"142 value(s) on 120 element(s)/type(s) updated, 3 failed (see the log). One Undo reverts the sync."</summary>
    public string Summary =>
        $"{UpdatedValues} value(s) on {UpdatedTargets} element(s)/type(s) updated" +
        (Failures.Count > 0 ? $", {Failures.Count} failed (see the log)" : "") +
        (WarningsDismissed > 0 ? $", {WarningsDismissed} Revit warning(s) noted" : "") +
        (UpdatedTargets > 0 ? ". One Undo (\"Parameter Sync\") reverts the whole sync." : ". Nothing was changed.");
}

/// <summary>A target that was rolled back, and why.</summary>
public sealed record SyncFailure(string Target, string Reason);
