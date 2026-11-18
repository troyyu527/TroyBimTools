using ModelHealthChecker.Engine.Models;
using ModelHealthChecker.Engine.Services;

namespace BimHealthCloud.Bundle;

/// <summary>
/// One HealthCheck work item's files: reads rules.json from the work folder, runs the scan it is given and
/// writes scan-result.json there. Kept apart from Revit, so the file handling is tested without it.
/// </summary>
public static class ScanJob
{
    /// <summary>The activity's localName for the rules argument.</summary>
    public const string RulesFile = "rules.json";

    /// <summary>The activity's localName for the result argument.</summary>
    public const string ResultFile = "scan-result.json";

    public static ScanResult Run(string workFolder, Func<RuleSetParseResult, ScanResult> scan, Action<string> log)
    {
        string rulesPath = Path.Combine(workFolder, RulesFile);
        if (!File.Exists(rulesPath))
        {
            throw new FileNotFoundException($"The work item has no {RulesFile}: check the activity's rules argument.", rulesPath);
        }

        // A broken rule file is not fatal: its problems go into the result's RuleProblems, as in the add-in.
        RuleSetParseResult rules = new RuleStore().Load(rulesPath);
        log($"Rules \"{rules.RuleSet.Name}\" {rules.RuleSet.Version}: {rules.RuleSet.Rules.Count} rules, {rules.Problems.Count} problems.");

        ScanResult result = scan(rules);
        File.WriteAllText(Path.Combine(workFolder, ResultFile), ScanResultJson.Serialize(result));
        log($"Scanned {result.ElementCount} elements in {result.DurationMs} ms: {result.Issues.Count} issues " +
            $"({result.Counts.Critical} critical, {result.Counts.Warning} warning, {result.Counts.Info} info), score {result.Score}; wrote {ResultFile}.");
        return result;
    }
}
