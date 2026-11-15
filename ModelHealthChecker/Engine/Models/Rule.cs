namespace ModelHealthChecker.Engine.Models;

/// <summary>How bad a failed check is. Critical and Warning count toward the health score; Info doesn't.</summary>
public enum Severity
{
    Critical,
    Warning,
    Info,
}

/// <summary>Whether a rule reads the element's own parameter or its type's parameter.</summary>
public enum RuleTarget
{
    Instance,
    Type,

    /// <summary>The instance's parameter if it has one, else the type's (families differ, e.g. column material).</summary>
    InstanceOrType,
}

/// <summary>The kinds of check a rule can make.</summary>
public enum CheckKind
{
    /// <summary>The parameter exists and has a value.</summary>
    Required,

    /// <summary>A value, when there is one, matches a regular expression.</summary>
    Regex,

    /// <summary>A value, when there is one, is one of a list (case-insensitive).</summary>
    AllowedValues,

    /// <summary>A number, when there is one, lies within Min..Max in the rule's unit.</summary>
    NumericRange,
}

/// <summary>
/// Which parameter a rule reads. Matched in this order: built-in parameter, shared parameter GUID, name —
/// so a rule can name a built-in parameter and fall back to a family parameter's name.
/// </summary>
public sealed record ParameterRef(string? BuiltIn, Guid? Shared, string? Name)
{
    /// <summary>The keys to look for, best first (see ParameterKey).</summary>
    public IEnumerable<string> CandidateKeys()
    {
        if (!string.IsNullOrWhiteSpace(BuiltIn))
        {
            yield return "BIP:" + BuiltIn;
        }

        if (Shared is { } guid && guid != Guid.Empty)
        {
            yield return "SP:" + guid.ToString("D");
        }

        if (!string.IsNullOrWhiteSpace(Name))
        {
            yield return "NAME:" + Name;
        }
    }

    /// <summary>A short label for messages: the name if given, else the built-in name or GUID.</summary>
    public string Label => Name ?? BuiltIn ?? Shared?.ToString("D") ?? "(none)";
}

/// <summary>The check part of a rule. Only the fields of its kind are set.</summary>
public sealed record RuleCheck(
    CheckKind Kind,
    string? Pattern = null,
    IReadOnlyList<string>? Allowed = null,
    double? Min = null,
    double? Max = null,
    string? Unit = null);

/// <summary>One rule from a rule file.</summary>
/// <param name="Category">A BuiltInCategory name, e.g. "OST_Walls".</param>
public sealed record Rule(
    string Id,
    string Category,
    ParameterRef Parameter,
    RuleTarget Target,
    RuleCheck Check,
    Severity Severity,
    string Message);

/// <summary>A rule file: its rules and the categories checked for duplicate Mark values.</summary>
public sealed record RuleSet(
    string Name,
    string Version,
    IReadOnlyList<Rule> Rules,
    IReadOnlyList<string> DuplicateMarkCategories)
{
    public const int CurrentSchemaVersion = 1;

    public static RuleSet Empty { get; } = new("(none)", "0", Array.Empty<Rule>(), Array.Empty<string>());

    /// <summary>
    /// A project's rules on top of these: a project rule with the same id (case-insensitive) replaces the
    /// base rule in place; new ones are added at the end. Duplicate-Mark categories are combined. The
    /// result is named after the project file.
    /// </summary>
    public RuleSet MergedWith(RuleSet project)
    {
        var byId = project.Rules.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        var merged = Rules.Select(r => byId.Remove(r.Id, out Rule? replacement) ? replacement : r).ToList();
        merged.AddRange(project.Rules.Where(r => byId.ContainsKey(r.Id)));

        var categories = DuplicateMarkCategories.Concat(project.DuplicateMarkCategories)
            .Distinct(StringComparer.Ordinal).ToList();
        return new RuleSet(project.Name, project.Version, merged, categories);
    }
}

/// <summary>A problem with a rule (bad JSON, unknown unit, …). The rule is skipped; the scan goes on.</summary>
/// <param name="RuleId">The rule's id, or null when the rule had none.</param>
/// <param name="Source">Where it came from: the rule file's name or "evaluation".</param>
public sealed record RuleProblem(string? RuleId, string Source, string Message);
