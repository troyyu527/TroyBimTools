using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Models;

/// <summary>One scan in the history (F8): when, what, and how healthy.</summary>
public sealed record HistoryLine(DateTime TimeUtc, string Scope, double Score, int Critical, int Warning, int Info,
    int Elements, string RuleSetVersion)
{
    public static HistoryLine From(ScanResult scan) =>
        new(scan.StartedUtc, scan.Scope, scan.Score, scan.Counts.Critical, scan.Counts.Warning, scan.Counts.Info,
            scan.ElementCount, scan.RuleSetVersion);
}

/// <summary>Pure helpers for the pane's trend: the last scans of the same scope, oldest first.</summary>
public static class ScoreHistory
{
    public const int TrendLength = 10;

    /// <summary>
    /// The last <see cref="TrendLength"/> scans with the same scope kind as <paramref name="scope"/>
    /// ("model", or any "view: …", or any "selection …"), oldest first. Different scopes aren't comparable.
    /// </summary>
    public static IReadOnlyList<HistoryLine> Trend(IEnumerable<HistoryLine> lines, string scope) =>
        lines.Where(l => ScopeKindOf(l.Scope) == ScopeKindOf(scope))
            .OrderBy(l => l.TimeUtc)
            .TakeLast(TrendLength)
            .ToList();

    /// <summary>"80.6 → 82.0 (+1.4) over 3 scans", or a note when there is nothing to compare yet.</summary>
    public static string Describe(IReadOnlyList<HistoryLine> trend)
    {
        if (trend.Count < 2)
        {
            return "First scan of this scope; the trend starts with the next one.";
        }

        double change = trend[^1].Score - trend[0].Score;
        string sign = change >= 0 ? "+" : "−";
        return FormattableString.Invariant(
            $"{trend[0].Score:0.0} → {trend[^1].Score:0.0} ({sign}{Math.Abs(change):0.0}) over {trend.Count} scans");
    }

    private static string ScopeKindOf(string scope) =>
        scope.StartsWith("view", StringComparison.Ordinal) ? "view"
        : scope.StartsWith("selection", StringComparison.Ordinal) ? "selection"
        : scope;
}
