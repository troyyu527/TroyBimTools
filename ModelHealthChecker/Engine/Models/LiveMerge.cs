namespace ModelHealthChecker.Engine.Models;

/// <summary>Element ids an updater reported since the last re-check.</summary>
public sealed record LiveChangeSet(IReadOnlyCollection<long> Modified, IReadOnlyCollection<long> Added, IReadOnlyCollection<long> Deleted)
{
    public static LiveChangeSet Empty { get; } = new(Array.Empty<long>(), Array.Empty<long>(), Array.Empty<long>());

    public bool IsEmpty => Modified.Count == 0 && Added.Count == 0 && Deleted.Count == 0;

    /// <summary>Two batches as one: an element deleted later is only "deleted"; one added then modified stays "added".</summary>
    public LiveChangeSet Then(LiveChangeSet next)
    {
        var deleted = Deleted.Concat(next.Deleted).ToHashSet();
        var added = Added.Concat(next.Added).Where(id => !deleted.Contains(id)).ToHashSet();
        var modified = Modified.Concat(next.Modified).Where(id => !deleted.Contains(id) && !added.Contains(id)).ToHashSet();
        return new LiveChangeSet(modified, added, deleted);
    }
}

/// <summary>
/// The result of re-checking changed elements in live mode (F9).
/// </summary>
/// <param name="Rechecked">Elements whose own issues were recomputed (the changed ones, plus the instances of changed types).</param>
/// <param name="Deleted">Elements that no longer exist.</param>
/// <param name="ElementIssues">The new issues of the rechecked elements (rules and per-element built-in checks).</param>
/// <param name="WarningIssues">All Revit-warning issues of the model now (doc.GetWarnings() is cheap, so it is re-read whole).</param>
/// <param name="DuplicateMarkIssues">All duplicate-Mark issues now (they depend on other elements, so they are recomputed whole).</param>
/// <param name="Added">How many rechecked elements are new since the scan (for the score's element count).</param>
public sealed record LiveDelta(
    IReadOnlySet<long> Rechecked,
    IReadOnlySet<long> Deleted,
    IReadOnlyList<Issue> ElementIssues,
    IReadOnlyList<Issue> WarningIssues,
    IReadOnlyList<Issue> DuplicateMarkIssues,
    int Added,
    long DurationMs);

/// <summary>Applies a LiveDelta to the last scan: what changed is replaced, the rest kept. Pure.</summary>
public static class LiveMerge
{
    private static bool IsWholeModelKind(Issue i) => i.Kind is IssueKind.RevitWarning or IssueKind.DuplicateMark;

    public static ScanResult Apply(ScanResult scan, LiveDelta delta)
    {
        List<Issue> issues = scan.Issues
            .Where(i => !IsWholeModelKind(i) && !delta.Rechecked.Contains(i.ElementId) && !delta.Deleted.Contains(i.ElementId))
            .Concat(delta.ElementIssues.Where(i => !IsWholeModelKind(i)))
            .Concat(delta.WarningIssues)
            .Concat(delta.DuplicateMarkIssues)
            .OrderBy(i => i.Severity)
            .ThenBy(i => i.RuleId, StringComparer.Ordinal)
            .ThenBy(i => i.ElementId)
            .ToList();

        int elements = Math.Max(0, scan.ElementCount + delta.Added - delta.Deleted.Count);
        SeverityCounts counts = SeverityCounts.Of(issues);
        return scan with
        {
            Issues = issues,
            Counts = counts,
            ElementCount = elements,
            Score = HealthScore.Compute(elements, issues),
        };
    }
}
