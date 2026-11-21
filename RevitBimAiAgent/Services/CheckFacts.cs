using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using ModelHealthChecker.Engine.Models;
using ModelHealthChecker.Engine.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// The facts the code checks need (Step 6), read in one scope: the active view, the selection, or the model.
/// Lengths in millimetres. Revit's thread only.
/// </summary>
internal static class CheckFacts
{
    public static FactsPage<StairFact> Stairs(UIDocument uiDocument, ScopeArgs args)
    {
        (IEnumerable<Element> elements, string scope) = InScope(uiDocument, args, BuiltInCategory.OST_Stairs);
        return new FactsPage<StairFact>(scope, StairsOf(uiDocument.Document, elements));
    }

    public static FactsPage<DoorFact> Doors(UIDocument uiDocument, ScopeArgs args)
    {
        (IEnumerable<Element> elements, string scope) = InScope(uiDocument, args, BuiltInCategory.OST_Doors);
        return new FactsPage<DoorFact>(scope, DoorsOf(uiDocument.Document, elements));
    }

    /// <summary>The whole model's stairs (the fact snapshot reads them without a view).</summary>
    public static List<StairFact> AllStairs(Document doc) =>
        StairsOf(doc, new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Stairs).WhereElementIsNotElementType());

    public static List<DoorFact> AllDoors(Document doc) =>
        DoorsOf(doc, new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType());

    private static List<StairFact> StairsOf(Document doc, IEnumerable<Element> elements)
    {
        var stairs = new List<StairFact>();
        foreach (Stairs s in elements.OfType<Stairs>())
        {
            // Revit's own computed values (Stairs.ActualRiserHeight, ActualTreadDepth), not the type's limits
            double? width = s.GetStairsRuns().Select(id => doc.GetElement(id)).OfType<StairsRun>().Select(r => (double?)Mm(r.ActualRunWidth)).Min();
            stairs.Add(new StairFact(s.Id.Value, s.Name, Mark(s), LevelName(doc, s.get_Parameter(BuiltInParameter.STAIRS_BASE_LEVEL_PARAM)),
                LevelName(doc, s.get_Parameter(BuiltInParameter.STAIRS_TOP_LEVEL_PARAM)), s.ActualRisersNumber,
                Math.Round(Mm(s.ActualRiserHeight), 1), Math.Round(Mm(s.ActualTreadDepth), 1), width is { } w ? Math.Round(w, 1) : null));
        }

        return stairs.OrderBy(s => s.Id).ToList();
    }

    private static List<DoorFact> DoorsOf(Document doc, IEnumerable<Element> elements)
    {
        var doors = new List<DoorFact>();
        foreach (FamilyInstance door in elements.OfType<FamilyInstance>())
        {
            // The type's Width is the nominal leaf width; some families keep it on the instance
            Parameter? width = door.Symbol?.get_Parameter(BuiltInParameter.DOOR_WIDTH) is { HasValue: true } typeWidth ? typeWidth
                : door.get_Parameter(BuiltInParameter.DOOR_WIDTH) is { HasValue: true } instanceWidth ? instanceWidth
                : door.Symbol?.get_Parameter(BuiltInParameter.FAMILY_WIDTH_PARAM);
            doors.Add(new DoorFact(door.Id.Value, $"{door.Symbol?.FamilyName}: {door.Name}", Mark(door), doc.GetElement(door.LevelId)?.Name,
                width is { HasValue: true, StorageType: StorageType.Double } ? Math.Round(Mm(width.AsDouble()), 1) : null));
        }

        return doors.OrderBy(d => d.Id).ToList();
    }

    /// <summary>The elements of a category in the scope, and how the scope reads ("view: L2", "selection (3)", "model").</summary>
    private static (IEnumerable<Element> Elements, string Scope) InScope(UIDocument uiDocument, ScopeArgs args, BuiltInCategory category)
    {
        Document doc = uiDocument.Document;
        switch (args.Resolved)
        {
            case ScopeArgs.Selection:
                ICollection<ElementId> selected = uiDocument.Selection.GetElementIds();
                if (selected.Count == 0)
                {
                    throw new InvalidOperationException("Nothing is selected. Select the elements first, or check the view or the model.");
                }

                return (new FilteredElementCollector(doc, selected).OfCategory(category).WhereElementIsNotElementType(), $"selection ({selected.Count})");
            case ScopeArgs.Model:
                return (new FilteredElementCollector(doc).OfCategory(category).WhereElementIsNotElementType(), "model");
            default:
                View view = uiDocument.ActiveView;
                return (new FilteredElementCollector(doc, view.Id).OfCategory(category).WhereElementIsNotElementType(), $"view: {view.Name}");
        }
    }

    private static string? Mark(Element e) => e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() is { Length: > 0 } mark ? mark : null;

    private static string? LevelName(Document doc, Parameter? parameter) =>
        parameter?.AsElementId() is { } id && id != ElementId.InvalidElementId ? doc.GetElement(id)?.Name : null;

    private static double Mm(double feet) => UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);
}

/// <summary>
/// The Model Health Checker's engine with its default rules (Step 6), and the elements its last run flagged, for
/// isolate_issues. Reads only. Revit's thread only.
/// </summary>
internal sealed class HealthRunner
{
    /// <summary>Rules with most issues in the summary.</summary>
    public const int TopRules = 5;

    private long[] _issueIds = [];

    /// <summary>The default rules shipped beside the add-in (DefaultRules\default-rules.json, from the Health Checker).</summary>
    public static string RulesPath => RuleStore.DefaultRulesPath(System.IO.Path.GetDirectoryName(typeof(HealthRunner).Assembly.Location)!);

    public HealthSummary Run(UIDocument uiDocument, ScopeArgs args)
    {
        Document doc = uiDocument.Document;
        ScanScope scope = args.Resolved switch
        {
            ScopeArgs.Selection => uiDocument.Selection.GetElementIds() is { Count: > 0 } ids
                ? ScanScope.Selection(ids.Select(i => i.Value).ToList())
                : throw new InvalidOperationException("Nothing is selected. Select the elements first, or check the view or the model."),
            ScopeArgs.Model => ScanScope.WholeModel,
            _ => ScanScope.View(uiDocument.ActiveView.Id.Value, uiDocument.ActiveView.Name),
        };
        ScanResult result = Scan(doc, scope);
        _issueIds = IssueIds(result);
        return Summarize(result);
    }

    /// <summary>A scan with the default rules (the fact snapshot runs it on the whole model).</summary>
    public static ScanResult Scan(Document doc, ScanScope scope) =>
        new ScanService(new RevitElementReader(), new RevitWarningReader()).Scan(doc, new RuleStore().Load(RulesPath), scope);

    /// <summary>The engine's result as the agent gets it: score, counts and the rules with most issues. Pure.</summary>
    public static HealthSummary Summarize(ScanResult result)
    {
        List<HealthRuleCount> top = result.Issues.GroupBy(i => i.RuleId)
            .Select(g => new HealthRuleCount(g.Key, g.First().Severity.ToString().ToLowerInvariant(), g.Count(), g.First().Message))
            .OrderByDescending(r => r.Issues).ThenBy(r => r.Rule, StringComparer.Ordinal).Take(TopRules).ToList();
        return new HealthSummary(result.Scope, $"{result.RuleSetName} {result.RuleSetVersion}".Trim(), result.ElementCount, Math.Round(result.Score, 1),
            result.Counts.Critical, result.Counts.Warning, result.Counts.Info, top, IssueIds(result).Length,
            result.RuleProblems.Select(p => p.Message).Take(5).ToList(), result.DurationMs);
    }

    private static long[] IssueIds(ScanResult result) => result.Issues.Select(i => i.ElementId).Where(id => id > 0).Distinct().ToArray();

    public IsolateIssuesResult IsolateIssues(UIDocument uiDocument)
    {
        if (_issueIds.Length == 0)
        {
            throw new InvalidOperationException("There are no issues to isolate: run the health check first (it found none, or hasn't run).");
        }

        ViewActionResult isolated = ViewActions.Isolate(uiDocument, _issueIds);
        return new IsolateIssuesResult(isolated.View, isolated.Count,
            isolated.Missing.Count > 0 ? $"{isolated.Missing.Count} elements with issues aren't in this view." : "Reset with reset_isolation.");
    }
}
