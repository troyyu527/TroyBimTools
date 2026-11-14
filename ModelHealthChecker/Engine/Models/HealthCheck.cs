namespace ModelHealthChecker.Engine.Models;

/// <summary>The issues of a full check and how many distinct elements were checked (the score's base).</summary>
public sealed record HealthCheckResult(RuleEvaluation Evaluation, int CheckedElements);

/// <summary>
/// One full health check on plain facts: the rule set's rules and duplicate Marks, plus the built-in
/// checks. Checked elements are the elements read plus any other element a Revit warning names, so a
/// warning on a floor (a category no rule reads) still counts in the score. Pure.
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

        var ids = new HashSet<long>(elements.Select(e => e.Id));
        ids.UnionWith(warnings.SelectMany(w => w.Elements).Select(e => e.Id));
        return new HealthCheckResult(new RuleEvaluation(issues, rules.Problems), ids.Count);
    }

    public static HealthCheckResult Run(RuleSet ruleSet, ModelFacts facts) =>
        Run(ruleSet, facts.Elements, facts.Types, facts.Warnings);
}
