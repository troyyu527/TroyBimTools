using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Models;

/// <summary>
/// Pure helpers for acting on issues in the view: which elements, how bad, which color. No Revit types,
/// so the choices are unit-tested.
/// </summary>
public static class IssueTargets
{
    /// <summary>Each element once, at its worst severity (Critical beats Warning beats Info).</summary>
    public static IReadOnlyDictionary<long, Severity> WorstByElement(IEnumerable<Issue> issues)
    {
        var worst = new Dictionary<long, Severity>();
        foreach (Issue issue in issues)
        {
            if (!worst.TryGetValue(issue.ElementId, out Severity current) || issue.Severity < current)
            {
                worst[issue.ElementId] = issue.Severity;
            }
        }

        return worst;
    }

    /// <summary>
    /// The view color for a severity (RGB): red, orange, teal — the same hues as the pane's dots. Info is teal,
    /// not blue: blue would look like Revit's own selection highlight.
    /// </summary>
    public static (byte R, byte G, byte B) ColorOf(Severity severity) => severity switch
    {
        Severity.Critical => (220, 38, 38),
        Severity.Warning => (245, 158, 11),
        _ => (13, 148, 136),
    };
}
