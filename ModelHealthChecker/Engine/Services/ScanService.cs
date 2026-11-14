using System.Diagnostics;
using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>
/// Runs one health scan of a Revit document: reads the facts the rules need in the chosen scope, the
/// warnings in that scope, then the pure checks. Reads only; never opens a transaction (N2).
/// </summary>
public sealed class ScanService
{
    private readonly RevitElementReader _elements;
    private readonly RevitWarningReader _warnings;

    public ScanService(RevitElementReader elements, RevitWarningReader warnings)
    {
        _elements = elements;
        _warnings = warnings;
    }

    public ScanResult Scan(Document doc, RuleSetParseResult rules, ScanScope scope)
    {
        DateTime startedUtc = DateTime.UtcNow;
        var watch = Stopwatch.StartNew();
        var problems = new List<RuleProblem>(rules.Problems);

        IReadOnlyList<BuiltInCategory> categories = CategoriesFor(rules.RuleSet, problems);
        var (elements, types) = _elements.Read(doc, categories, scope);
        IReadOnlyList<WarningFact> warnings = _warnings.Read(doc, RevitElementReader.ScopeIds(doc, scope));
        HealthCheckResult check = HealthCheck.Run(rules.RuleSet, elements, types, warnings);

        return ScanResult.From(doc.Title, doc.Application.VersionBuild, scope.Label, rules.RuleSet, check.Evaluation,
            problems, check.CheckedElements, startedUtc, watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// The categories to read: every rule's, the duplicate-Mark list, and Rooms (built-in room checks).
    /// A name Revit doesn't know is reported; its rules simply find no elements.
    /// </summary>
    internal static IReadOnlyList<BuiltInCategory> CategoriesFor(RuleSet ruleSet, List<RuleProblem> problems)
    {
        var categories = new HashSet<BuiltInCategory> { BuiltInCategory.OST_Rooms };
        foreach (string name in ruleSet.Rules.Select(r => r.Category).Concat(ruleSet.DuplicateMarkCategories).Distinct())
        {
            if (Enum.TryParse(name, out BuiltInCategory category) && Enum.IsDefined(category))
            {
                categories.Add(category);
            }
            else
            {
                problems.Add(new RuleProblem(null, "scan", $"Revit has no category \"{name}\"; rules for it find nothing."));
            }
        }

        return categories.ToList();
    }
}
