namespace ModelHealthChecker.Engine.Models;

/// <summary>Issue counts per severity.</summary>
public sealed record SeverityCounts(int Critical, int Warning, int Info)
{
    public static SeverityCounts Of(IEnumerable<Issue> issues)
    {
        int critical = 0, warning = 0, info = 0;
        foreach (Issue issue in issues)
        {
            switch (issue.Severity)
            {
                case Severity.Critical: critical++; break;
                case Severity.Warning: warning++; break;
                default: info++; break;
            }
        }

        return new SeverityCounts(critical, warning, info);
    }
}

/// <summary>
/// The model's health score, 0–100: the share of checked elements without problems, where an element
/// whose worst issue is critical counts as fully unhealthy and one whose worst issue is a warning counts
/// half. Info issues don't count, and an element with several issues counts once.
/// score = 100 × (1 − (critical elements + 0.5 × warning elements) / checked elements), one decimal.
/// (The first formula, penalty per 1,000 elements, gave 0 on the Snowdon Towers sample: Step 2 Findings.)
/// </summary>
public static class HealthScore
{
    public const double WarningWeight = 0.5;

    public static double Compute(int elementCount, IEnumerable<Issue> issues)
    {
        if (elementCount <= 0)
        {
            return 100;
        }

        var worst = new Dictionary<long, Severity>();
        foreach (Issue issue in issues)
        {
            if (issue.Severity == Severity.Info)
            {
                continue;
            }

            if (!worst.TryGetValue(issue.ElementId, out Severity current) || issue.Severity < current)
            {
                worst[issue.ElementId] = issue.Severity; // Critical < Warning in the enum
            }
        }

        int critical = worst.Values.Count(s => s == Severity.Critical);
        int warning = worst.Count - critical;
        double unhealthy = Math.Min(elementCount, critical + WarningWeight * warning);
        return Math.Round(100 * (1 - unhealthy / elementCount), 1, MidpointRounding.AwayFromZero);
    }
}
