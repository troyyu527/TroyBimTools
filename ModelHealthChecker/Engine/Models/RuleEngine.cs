using System.Globalization;
using System.Text.RegularExpressions;

namespace ModelHealthChecker.Engine.Models;

/// <summary>The issues a rule set found, and the rules that couldn't be applied (with why).</summary>
public sealed record RuleEvaluation(IReadOnlyList<Issue> Issues, IReadOnlyList<RuleProblem> Problems);

/// <summary>
/// Applies a rule set to element facts. Pure: no Revit, no files, so it is tested on snapshots.
/// Required flags a missing parameter or an empty value; the other checks only judge values that are
/// there (pair them with a Required rule when the value must exist).
/// </summary>
public static class RuleEngine
{
    public const string DuplicateMarkCheckId = "BUILTIN-DUPLICATE-MARK";
    public const string MarkKey = "BIP:ALL_MODEL_MARK";

    /// <summary>Numbers this close to a limit count as on it (internal units: feet and their powers).</summary>
    private const double Tolerance = 1e-9;

    public static RuleEvaluation Evaluate(RuleSet ruleSet, IReadOnlyList<ElementFacts> elements, IReadOnlyList<TypeFacts> types)
    {
        var typesById = types.ToDictionary(t => t.Id);
        var issues = new List<Issue>();
        var problems = new List<RuleProblem>();

        foreach (Rule rule in ruleSet.Rules)
        {
            var context = new RuleContext(rule, problems);
            foreach (ElementFacts element in elements.Where(e => e.BuiltInCategory == rule.Category))
            {
                Issue? issue = Check(context, element, typesById);
                if (issue is not null)
                {
                    issues.Add(issue);
                }

                if (context.Stopped)
                {
                    break;
                }
            }
        }

        issues.AddRange(DuplicateMarks(ruleSet.DuplicateMarkCategories, elements));

        List<Issue> ordered = issues
            .OrderBy(i => i.Severity)
            .ThenBy(i => i.RuleId, StringComparer.Ordinal)
            .ThenBy(i => i.ElementId)
            .ToList();
        return new RuleEvaluation(ordered, problems);
    }

    private static Issue? Check(RuleContext context, ElementFacts element, IReadOnlyDictionary<long, TypeFacts> typesById)
    {
        Rule rule = context.Rule;
        TypeFacts? type = element.TypeId is { } typeId && typesById.TryGetValue(typeId, out TypeFacts? found) ? found : null;
        bool onType = rule.Target == RuleTarget.Type;
        ParameterFact? parameter;
        switch (rule.Target)
        {
            case RuleTarget.Type when type is null:
                return MakeIssue(rule, element, IssueKind.NoType, null, onType, null,
                    "The element has no type, so its type parameter can't be checked.");
            case RuleTarget.Type:
                parameter = Find(type!.Parameters, rule.Parameter);
                break;
            case RuleTarget.InstanceOrType:
                parameter = Find(element.Parameters, rule.Parameter);
                if (parameter is null && type is not null)
                {
                    parameter = Find(type.Parameters, rule.Parameter);
                    onType = parameter is not null;
                }

                break;
            default:
                parameter = Find(element.Parameters, rule.Parameter);
                break;
        }

        if (parameter is null || IsEmpty(parameter))
        {
            if (rule.Check.Kind != CheckKind.Required)
            {
                return null; // Only Required judges absence.
            }

            return parameter is null
                ? MakeIssue(rule, element, IssueKind.MissingParameter, null, onType, null,
                    $"{(onType ? "The type" : "The element")} has no parameter \"{rule.Parameter.Label}\".")
                : MakeIssue(rule, element, IssueKind.MissingValue, parameter, onType, null,
                    $"\"{parameter.Name}\" is empty.");
        }

        string value = parameter.DisplayValue ?? "";
        switch (rule.Check.Kind)
        {
            case CheckKind.Required:
                return null;

            case CheckKind.Regex:
                bool matches;
                try
                {
                    matches = context.Regex!.IsMatch(value);
                }
                catch (RegexMatchTimeoutException)
                {
                    context.Stop($"The pattern took longer than {RuleSetParser.RegexTimeout.TotalMilliseconds} ms on \"{value}\"; the rule was stopped.");
                    return null;
                }

                return matches ? null : MakeIssue(rule, element, IssueKind.InvalidFormat, parameter, onType, value,
                    $"\"{value}\" doesn't match {rule.Check.Pattern}.");

            case CheckKind.AllowedValues:
                return rule.Check.Allowed!.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase)
                    ? null
                    : MakeIssue(rule, element, IssueKind.NotAllowed, parameter, onType, value,
                        $"\"{value}\" is not one of: {string.Join(", ", rule.Check.Allowed!)}.");

            case CheckKind.NumericRange:
                return CheckRange(context, element, parameter, onType);

            default:
                return null;
        }
    }

    private static Issue? CheckRange(RuleContext context, ElementFacts element, ParameterFact parameter, bool onType)
    {
        Rule rule = context.Rule;
        RuleCheck check = rule.Check;
        Dimension parameterDimension = UnitConversion.DimensionOf(parameter.StorageType, parameter.DataType);
        UnitConversion.TryGetDimension(check.Unit, out Dimension ruleDimension);

        if (parameterDimension == Dimension.Unsupported || parameter.RawNumber is null)
        {
            context.Stop($"\"{parameter.Name}\" is a {parameter.StorageType} value ({parameter.DataType ?? "no spec"}); " +
                         "range rules work on lengths, areas, volumes and plain numbers.");
            return null;
        }

        if (parameterDimension != ruleDimension)
        {
            context.Stop($"The rule's unit \"{check.Unit}\" is {Describe(ruleDimension)}, but \"{parameter.Name}\" " +
                         $"is {Describe(parameterDimension)}.");
            return null;
        }

        double raw = parameter.RawNumber.Value;
        bool tooSmall = check.Min is { } min && raw < UnitConversion.ToInternal(min, check.Unit) - Tolerance;
        bool tooLarge = check.Max is { } max && raw > UnitConversion.ToInternal(max, check.Unit) + Tolerance;
        if (!tooSmall && !tooLarge)
        {
            return null;
        }

        string actual = Format(UnitConversion.FromInternal(raw, check.Unit), check.Unit);
        string limit = (check.Min, check.Max) switch
        {
            ({ } lo, { } hi) => $"allowed {Format(lo, null)}–{Format(hi, check.Unit)}",
            ({ } lo, null) => $"minimum {Format(lo, check.Unit)}",
            (null, { } hi) => $"maximum {Format(hi, check.Unit)}",
            _ => "",
        };
        return MakeIssue(rule, element, IssueKind.OutOfRange, parameter, onType, parameter.DisplayValue,
            $"{actual} ({limit}).");
    }

    private static IEnumerable<Issue> DuplicateMarks(IReadOnlyList<string> categories, IReadOnlyList<ElementFacts> elements)
    {
        foreach (string category in categories)
        {
            var marked = elements
                .Where(e => e.BuiltInCategory == category)
                .Select(e => (Element: e, Mark: e.Parameters.FirstOrDefault(p => p.Key == MarkKey)))
                .Where(x => x.Mark is not null && !IsEmpty(x.Mark))
                .GroupBy(x => x.Mark!.DisplayValue!.Trim(), StringComparer.Ordinal)
                .Where(g => g.Count() > 1);

            foreach (var group in marked)
            {
                int count = group.Count();
                foreach (var (element, mark) in group)
                {
                    yield return new Issue(DuplicateMarkCheckId, IssueKind.DuplicateMark, Severity.Warning,
                        element.Id, element.UniqueId, element.Category, element.FamilyName, element.TypeName,
                        element.LevelName, element.TypeId, mark!.Name, mark.Key, IsTypeParameter: false,
                        mark.DisplayValue, $"Duplicate Mark in {element.Category}",
                        $"Mark \"{group.Key}\" is used by {count} elements.");
                }
            }
        }
    }

    private static ParameterFact? Find(IReadOnlyList<ParameterFact> parameters, ParameterRef reference)
    {
        foreach (string key in reference.CandidateKeys())
        {
            ParameterFact? found = parameters.FirstOrDefault(p => p.Key == key);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>No value: Revit says so, the text is blank, or an ElementId points nowhere (-1).</summary>
    private static bool IsEmpty(ParameterFact parameter) =>
        !parameter.HasValue
        || (parameter.StorageType == "String" && string.IsNullOrWhiteSpace(parameter.DisplayValue))
        || (parameter.StorageType == "ElementId" && parameter.RawNumber is null or -1);

    private static Issue MakeIssue(Rule rule, ElementFacts element, IssueKind kind, ParameterFact? parameter,
        bool onType, string? value, string detail) =>
        new(rule.Id, kind, rule.Severity, element.Id, element.UniqueId, element.Category, element.FamilyName,
            element.TypeName, element.LevelName, element.TypeId, parameter?.Name ?? rule.Parameter.Label,
            parameter?.Key, onType, value, rule.Message, detail);

    private static string Format(double value, string? unit)
    {
        string number = Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(unit) ? number : $"{number} {unit}";
    }

    private static string Describe(Dimension dimension) => dimension switch
    {
        Dimension.Number => "a plain number",
        Dimension.Area => "an area",
        _ => "a " + dimension.ToString().ToLowerInvariant(),
    };

    /// <summary>Per-rule state: its compiled pattern, and whether it was stopped by a problem.</summary>
    private sealed class RuleContext
    {
        private readonly List<RuleProblem> _problems;

        public RuleContext(Rule rule, List<RuleProblem> problems)
        {
            Rule = rule;
            _problems = problems;
            if (rule.Check.Kind == CheckKind.Regex)
            {
                Regex = new Regex(rule.Check.Pattern!, RegexOptions.CultureInvariant, RuleSetParser.RegexTimeout);
            }
        }

        public Rule Rule { get; }

        public Regex? Regex { get; }

        public bool Stopped { get; private set; }

        /// <summary>Records why the rule can't be applied and stops it for the rest of the scan.</summary>
        public void Stop(string message)
        {
            _problems.Add(new RuleProblem(Rule.Id, "evaluation", message));
            Stopped = true;
        }
    }
}
