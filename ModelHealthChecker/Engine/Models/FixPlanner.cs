namespace ModelHealthChecker.Engine.Models;

/// <summary>
/// One parameter write: on an element, or once on a type (every instance of it changes).
/// <paramref name="Issues"/> are the issues the write resolves.
/// </summary>
public sealed record FixWrite(long TargetId, bool IsType, string ParameterKey, string ParameterName, string Value,
    IReadOnlyList<Issue> Issues);

/// <summary>An issue that can't be fixed, and why.</summary>
public sealed record FixSkip(Issue Issue, string Reason);

/// <summary>What Fix selected would do: the writes, and the issues it leaves alone.</summary>
public sealed record FixPlan(IReadOnlyList<FixWrite> Writes, IReadOnlyList<FixSkip> Skipped)
{
    public int IssueCount => Writes.Sum(w => w.Issues.Count);
}

/// <summary>
/// Turns issues into parameter writes (F6). Pure, so what Fix would change is tested and shown before
/// anything happens. An issue is fixable when its rule has a fix value and the value is there to replace
/// (empty, wrong format, not allowed). A type parameter is written once per type; two different fix values
/// for the same parameter are a conflict and neither is written.
/// </summary>
public static class FixPlanner
{
    private static readonly HashSet<IssueKind> Fixable = new() { IssueKind.MissingValue, IssueKind.InvalidFormat, IssueKind.NotAllowed };

    public static FixPlan Plan(IEnumerable<Issue> issues)
    {
        var skipped = new List<FixSkip>();
        var candidates = new List<(long Target, Issue Issue)>();
        foreach (Issue issue in issues)
        {
            if (issue.FixValue is null)
            {
                skipped.Add(new FixSkip(issue, "The rule has no fix."));
            }
            else if (!Fixable.Contains(issue.Kind))
            {
                skipped.Add(new FixSkip(issue, $"A {issue.Kind} issue can't be fixed by writing a value."));
            }
            else if (issue.ParameterKey is null)
            {
                skipped.Add(new FixSkip(issue, "The parameter is unknown."));
            }
            else if (issue.IsTypeParameter && issue.TypeId is null)
            {
                skipped.Add(new FixSkip(issue, "The element has no type."));
            }
            else
            {
                candidates.Add((issue.IsTypeParameter ? issue.TypeId!.Value : issue.ElementId, issue));
            }
        }

        var writes = new List<FixWrite>();
        foreach (var group in candidates.GroupBy(c => (c.Target, c.Issue.IsTypeParameter, c.Issue.ParameterKey)))
        {
            List<Issue> groupIssues = group.Select(c => c.Issue).ToList();
            List<string> values = groupIssues.Select(i => i.FixValue!).Distinct(StringComparer.Ordinal).ToList();
            if (values.Count > 1)
            {
                skipped.AddRange(groupIssues.Select(i => new FixSkip(i,
                    $"Rules give different fix values for \"{i.ParameterName}\": {string.Join(", ", values)}.")));
                continue;
            }

            Issue first = groupIssues[0];
            writes.Add(new FixWrite(group.Key.Target, group.Key.IsTypeParameter, first.ParameterKey!,
                first.ParameterName ?? first.ParameterKey!, values[0], groupIssues));
        }

        return new FixPlan(writes.OrderBy(w => w.TargetId).ThenBy(w => w.ParameterKey, StringComparer.Ordinal).ToList(), skipped);
    }
}
