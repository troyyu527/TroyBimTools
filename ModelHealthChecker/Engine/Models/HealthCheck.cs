namespace ModelHealthChecker.Engine.Models;

/// <summary>The issues of a full check and how many distinct elements were checked (the score's base).</summary>
public sealed record HealthCheckResult(RuleEvaluation Evaluation, int CheckedElements);

/// <summary>
/// One full health check on plain facts: the rule set's rules and duplicate Marks, plus the built-in
/// checks. Pure.
/// Checked elements (the score's base) are the elements some rule or check looks at: those of the rules'
/// categories, the duplicate-Mark categories and the built-in checks' categories, CAD imports, in-place
/// instances, and anything a Revit warning names. Other elements a snapshot happens to contain (e.g. walls
/// when no rule checks walls) don't count, so a snapshot and a live scan give the same score.
/// </summary>
public static class HealthCheck
{
    public static HealthCheckResult Run(RuleSet ruleSet, IReadOnlyList<ElementFacts> elements,
        IReadOnlyList<TypeFacts> types, IReadOnlyList<WarningFact> warnings)
    {
        RuleEvaluation rules = RuleEngine.Evaluate(ruleSet, elements, types);
        List<Issue> issues = rules.Issues
            .Concat(BuiltInChecks.Run(elements, warnings))
            .OrderBy(i => i.Severity)
            .ThenBy(i => i.RuleId, StringComparer.Ordinal)
            .ThenBy(i => i.ElementId)
            .ToList();

        HashSet<string> checkedCategories = CheckedCategories(ruleSet);
        var ids = new HashSet<long>(elements
            .Where(e => e.ImportKind is not null || e.IsInPlace || (e.BuiltInCategory is { } c && checkedCategories.Contains(c)))
            .Select(e => e.Id));
        ids.UnionWith(warnings.SelectMany(w => w.Elements).Select(e => e.Id));
        return new HealthCheckResult(new RuleEvaluation(issues, rules.Problems), ids.Count);
    }

    public static HealthCheckResult Run(RuleSet ruleSet, ModelFacts facts) =>
        Run(ruleSet, facts.Elements, facts.Types, facts.Warnings);

    /// <summary>The categories some rule or check looks at.</summary>
    public static HashSet<string> CheckedCategories(RuleSet ruleSet) =>
        ruleSet.Rules.Select(r => r.Category)
            .Concat(ruleSet.DuplicateMarkCategories)
            .Concat(BuiltInChecks.AlwaysReadCategories)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>The parameters some rule or check reads (a scan reads only these, not every parameter).</summary>
    public static IReadOnlyList<ParameterRef> NeededParameters(RuleSet ruleSet) =>
        ruleSet.Rules.Select(r => r.Parameter)
            .Append(new ParameterRef("ALL_MODEL_MARK", null, "Mark"))
            .Concat(BuiltInChecks.NeededParameters)
            .Distinct()
            .ToList();
}
