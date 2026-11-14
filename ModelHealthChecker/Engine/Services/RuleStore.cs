using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>
/// Loads the default rule file and, if given, a project's rule file on top of it. Missing or broken
/// files are reported as problems, never thrown, so a scan always runs with whatever rules loaded.
/// </summary>
public sealed class RuleStore
{
    /// <summary>Where the add-in's default rules are copied next to its DLL.</summary>
    public static string DefaultRulesPath(string assemblyFolder) =>
        Path.Combine(assemblyFolder, "DefaultRules", "default-rules.json");

    public RuleSetParseResult Load(string defaultRulesPath, string? projectRulesPath = null)
    {
        var problems = new List<RuleProblem>();
        RuleSet rules = Read(defaultRulesPath, problems);
        if (!string.IsNullOrEmpty(projectRulesPath))
        {
            RuleSet project = Read(projectRulesPath, problems);
            if (project.Rules.Count > 0 || project.DuplicateMarkCategories.Count > 0)
            {
                rules = rules.MergedWith(project);
            }
        }

        return new RuleSetParseResult(rules, problems);
    }

    private static RuleSet Read(string path, List<RuleProblem> problems)
    {
        string source = Path.GetFileName(path);
        if (!File.Exists(path))
        {
            problems.Add(new RuleProblem(null, source, $"Rule file not found: {path}"));
            return RuleSet.Empty;
        }

        RuleSetParseResult result = RuleSetParser.Parse(File.ReadAllText(path), source);
        problems.AddRange(result.Problems);
        return result.RuleSet;
    }
}
