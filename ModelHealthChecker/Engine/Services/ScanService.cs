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
        var (elements, types) = _elements.Read(doc, categories, scope, HealthCheck.NeededParameters(rules.RuleSet));
        IReadOnlyList<WarningFact> warnings = _warnings.Read(doc, RevitElementReader.ScopeIds(doc, scope));
        HealthCheckResult check = HealthCheck.Run(rules.RuleSet, elements, types, warnings);

        return ScanResult.From(doc.Title, doc.Application.VersionBuild, scope.Label, rules.RuleSet, check.Evaluation,
            problems, check.CheckedElements, startedUtc, watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// Live mode (F9): re-checks only what changed. The changed and added elements (and every instance of a
    /// changed type) get their issues recomputed; Revit warnings and duplicate Marks are recomputed whole,
    /// because they depend on other elements and are cheap to read.
    /// </summary>
    public LiveDelta Recheck(Document doc, RuleSetParseResult rules, LiveChangeSet changes)
    {
        var watch = Stopwatch.StartNew();
        RuleSet ruleSet = rules.RuleSet;
        IReadOnlyList<BuiltInCategory> categories = CategoriesFor(ruleSet, new List<RuleProblem>());

        var ids = new HashSet<long>();
        foreach (long id in changes.Modified.Concat(changes.Added))
        {
            Element? element = doc.GetElement(new ElementId(id));
            if (element is ElementType type && type.Category is not null)
            {
                ids.UnionWith(new FilteredElementCollector(doc).OfCategoryId(type.Category.Id).WhereElementIsNotElementType()
                    .Where(e => e.GetTypeId() == type.Id).Select(e => e.Id.Value));
            }
            else if (element is not null)
            {
                ids.Add(id);
            }
        }

        var (elements, types) = _elements.Read(doc, categories, ScanScope.Selection(ids.ToList()), HealthCheck.NeededParameters(ruleSet));
        List<Issue> elementIssues = HealthCheck.Run(ruleSet with { DuplicateMarkCategories = Array.Empty<string>() },
            elements, types, Array.Empty<WarningFact>()).Evaluation.Issues.ToList();

        List<Issue> warningIssues = BuiltInChecks.Run(Array.Empty<ElementFacts>(), _warnings.Read(doc)).ToList();

        List<BuiltInCategory> markCategories = ruleSet.DuplicateMarkCategories
            .Select(n => Enum.TryParse(n, out BuiltInCategory c) ? c : (BuiltInCategory?)null)
            .OfType<BuiltInCategory>().ToList();
        List<Issue> duplicateMarks = new();
        if (markCategories.Count > 0)
        {
            // Only the Mark is needed here, so read just that parameter (Step 6 finding: reading every
            // parameter of every door and window made a live update take 1.2 s).
            List<ElementFacts> marked = ReadMarks(doc, markCategories);
            duplicateMarks = RuleEngine.Evaluate(ruleSet with { Rules = Array.Empty<Rule>() }, marked, Array.Empty<TypeFacts>()).Issues.ToList();
        }

        return new LiveDelta(ids, changes.Deleted.ToHashSet(), elementIssues, warningIssues, duplicateMarks,
            changes.Added.Count, watch.ElapsedMilliseconds);
    }

    /// <summary>Elements of the categories with only their Mark, for the duplicate-Mark check.</summary>
    private static List<ElementFacts> ReadMarks(Document doc, List<BuiltInCategory> categories) =>
        new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(categories)).WhereElementIsNotElementType()
            .Select(e =>
            {
                string? mark = e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                var fact = new ParameterFact("Mark", RuleEngine.MarkKey, "String", !string.IsNullOrEmpty(mark), mark, null, null, false);
                return new ElementFacts(e.Id.Value, e.UniqueId, e.Category?.Name ?? "(no category)",
                    e.Category?.BuiltInCategory.ToString(), null, null, null, null, false, new[] { fact });
            })
            .ToList();

    /// <summary>
    /// The categories to read: every rule's, the duplicate-Mark list, and those the built-in checks need
    /// (rooms, ducts, pipes, electrical fixtures and devices).
    /// A name Revit doesn't know is reported; its rules simply find no elements.
    /// </summary>
    public static IReadOnlyList<BuiltInCategory> CategoriesFor(RuleSet ruleSet, List<RuleProblem> problems)
    {
        // Rooms, ducts, pipes and circuited devices are always read: the built-in checks look at them.
        var categories = BuiltInChecks.AlwaysReadCategories.Select(Enum.Parse<BuiltInCategory>).ToHashSet();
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
