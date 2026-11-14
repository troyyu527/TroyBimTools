using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModelHealthChecker.Engine.Models;

/// <summary>The rules that loaded, and a message for every rule or field that didn't.</summary>
public sealed record RuleSetParseResult(RuleSet RuleSet, IReadOnlyList<RuleProblem> Problems);

/// <summary>
/// Reads a rule file (JSON, schema 1) and validates every rule. A bad rule is listed in Problems and
/// skipped; the other rules still load. Pure: the caller reads the file.
/// </summary>
public static class RuleSetParser
{
    /// <summary>How long one regex match may take before the rule is treated as broken.</summary>
    public static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly HashSet<string> RuleFields = new(StringComparer.Ordinal)
    {
        "id", "category", "parameter", "target", "check", "severity", "message", "fix", "comment",
    };

    public static RuleSetParseResult Parse(string json, string source)
    {
        var problems = new List<RuleProblem>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            problems.Add(new RuleProblem(null, source, $"Not valid JSON: {ex.Message}"));
            return new RuleSetParseResult(RuleSet.Empty, problems);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                problems.Add(new RuleProblem(null, source, "The file must contain one JSON object."));
                return new RuleSetParseResult(RuleSet.Empty, problems);
            }

            int schema = root.TryGetProperty("schemaVersion", out JsonElement s) && s.TryGetInt32(out int v) ? v : 0;
            if (schema != RuleSet.CurrentSchemaVersion)
            {
                problems.Add(new RuleProblem(null, source,
                    $"schemaVersion must be {RuleSet.CurrentSchemaVersion} (found {(schema == 0 ? "none" : schema)})."));
                return new RuleSetParseResult(RuleSet.Empty, problems);
            }

            string name = OptionalString(root, "name") ?? "(unnamed rule set)";
            string version = OptionalString(root, "version") ?? "0";
            List<string> duplicateMark = ReadCategories(root, source, problems);
            List<Rule> rules = ReadRules(root, source, problems);
            return new RuleSetParseResult(new RuleSet(name, version, rules, duplicateMark), problems);
        }
    }

    private static List<string> ReadCategories(JsonElement root, string source, List<RuleProblem> problems)
    {
        var categories = new List<string>();
        if (!root.TryGetProperty("duplicateMarkCategories", out JsonElement array))
        {
            return categories;
        }

        if (array.ValueKind != JsonValueKind.Array)
        {
            problems.Add(new RuleProblem(null, source, "duplicateMarkCategories must be a list of category names."));
            return categories;
        }

        foreach (JsonElement item in array.EnumerateArray())
        {
            string? category = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (IsCategoryName(category))
            {
                categories.Add(category!);
            }
            else
            {
                problems.Add(new RuleProblem(null, source,
                    $"duplicateMarkCategories: \"{item}\" is not a category name like \"OST_Doors\"."));
            }
        }

        return categories;
    }

    private static List<Rule> ReadRules(JsonElement root, string source, List<RuleProblem> problems)
    {
        var rules = new List<Rule>();
        if (!root.TryGetProperty("rules", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            problems.Add(new RuleProblem(null, source, "The file has no \"rules\" list."));
            return rules;
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (JsonElement item in array.EnumerateArray())
        {
            index++;
            var errors = new List<string>();
            Rule? rule = item.ValueKind == JsonValueKind.Object ? ReadRule(item, errors) : null;
            string? id = item.ValueKind == JsonValueKind.Object ? OptionalString(item, "id") : null;
            if (item.ValueKind != JsonValueKind.Object)
            {
                errors.Add("must be a JSON object");
            }

            if (rule is not null && !ids.Add(rule.Id))
            {
                errors.Add($"the id \"{rule.Id}\" is used by an earlier rule");
                rule = null;
            }

            if (errors.Count > 0)
            {
                string who = id is null ? $"Rule #{index}" : $"Rule {id}";
                string action = rule is null ? "skipped" : "loaded";
                problems.Add(new RuleProblem(id, source, $"{who} {action}: {string.Join("; ", errors)}."));
            }

            if (rule is not null)
            {
                rules.Add(rule);
            }
        }

        return rules;
    }

    /// <summary>
    /// Reads one rule; returns null if it can't be used. Every message goes to errors; only the fatal ones
    /// (missing or invalid fields) stop the rule, an unknown field doesn't.
    /// </summary>
    private static Rule? ReadRule(JsonElement item, List<string> errors)
    {
        var fatal = new List<string>();

        foreach (JsonProperty property in item.EnumerateObject())
        {
            if (!RuleFields.Contains(property.Name))
            {
                errors.Add($"unknown field \"{property.Name}\" ignored");
            }
        }

        string? id = OptionalString(item, "id");
        if (string.IsNullOrWhiteSpace(id))
        {
            fatal.Add("\"id\" is missing");
        }

        string? category = OptionalString(item, "category");
        if (!IsCategoryName(category))
        {
            fatal.Add("\"category\" must be a category name like \"OST_Walls\"");
        }

        ParameterRef? parameter = ReadParameter(item, fatal);
        RuleTarget? target = ReadEnum<RuleTarget>(item, "target", RuleTarget.Instance, fatal);
        Severity? severity = ReadEnum<Severity>(item, "severity", null, fatal);

        string? message = OptionalString(item, "message");
        if (string.IsNullOrWhiteSpace(message))
        {
            fatal.Add("\"message\" is missing");
        }

        RuleCheck? check = ReadCheck(item, fatal);
        string? fix = ReadFix(item, check, fatal);

        errors.AddRange(fatal);
        if (fatal.Count > 0)
        {
            return null;
        }

        return new Rule(id!, category!, parameter!, target!.Value, check!, severity!.Value, message!, fix);
    }

    private static ParameterRef? ReadParameter(JsonElement item, List<string> fatal)
    {
        if (!item.TryGetProperty("parameter", out JsonElement p) || p.ValueKind != JsonValueKind.Object)
        {
            fatal.Add("\"parameter\" must be an object with builtIn, shared or name");
            return null;
        }

        string? builtIn = OptionalString(p, "builtIn");
        string? sharedText = OptionalString(p, "shared");
        string? name = OptionalString(p, "name");
        Guid? shared = null;
        if (sharedText is not null)
        {
            if (Guid.TryParse(sharedText, out Guid guid))
            {
                shared = guid;
            }
            else
            {
                fatal.Add($"parameter.shared \"{sharedText}\" is not a GUID");
                return null;
            }
        }

        if (string.IsNullOrWhiteSpace(builtIn) && shared is null && string.IsNullOrWhiteSpace(name))
        {
            fatal.Add("\"parameter\" needs builtIn, shared or name");
            return null;
        }

        return new ParameterRef(builtIn, shared, name);
    }

    private static RuleCheck? ReadCheck(JsonElement item, List<string> fatal)
    {
        if (!item.TryGetProperty("check", out JsonElement c) || c.ValueKind != JsonValueKind.Object)
        {
            fatal.Add("\"check\" must be an object with a kind");
            return null;
        }

        CheckKind? kind = ReadEnum<CheckKind>(c, "kind", null, fatal);
        switch (kind)
        {
            case CheckKind.Required:
                return new RuleCheck(CheckKind.Required);

            case CheckKind.Regex:
                string? pattern = OptionalString(c, "pattern");
                if (string.IsNullOrEmpty(pattern))
                {
                    fatal.Add("a regex check needs a \"pattern\"");
                    return null;
                }

                try
                {
                    _ = new Regex(pattern, RegexOptions.CultureInvariant, RegexTimeout);
                }
                catch (ArgumentException ex)
                {
                    fatal.Add($"the pattern is not a valid regular expression ({ex.Message})");
                    return null;
                }

                return new RuleCheck(CheckKind.Regex, Pattern: pattern);

            case CheckKind.AllowedValues:
                if (!c.TryGetProperty("values", out JsonElement values) || values.ValueKind != JsonValueKind.Array
                    || values.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.String)
                    || values.GetArrayLength() == 0)
                {
                    fatal.Add("an allowedValues check needs \"values\": a non-empty list of strings");
                    return null;
                }

                return new RuleCheck(CheckKind.AllowedValues,
                    Allowed: values.EnumerateArray().Select(v => v.GetString()!.Trim()).ToList());

            case CheckKind.NumericRange:
                double? min = OptionalNumber(c, "min", fatal);
                double? max = OptionalNumber(c, "max", fatal);
                string unit = OptionalString(c, "unit") ?? "";
                if (min is null && max is null)
                {
                    fatal.Add("a numericRange check needs \"min\", \"max\" or both");
                    return null;
                }

                if (min > max)
                {
                    fatal.Add($"min ({min}) is greater than max ({max})");
                    return null;
                }

                if (!UnitConversion.TryGetDimension(unit, out _))
                {
                    fatal.Add($"unknown unit \"{unit}\" (known: {string.Join(", ", UnitConversion.KnownUnits.Where(u => u != "").Order())}, or none)");
                    return null;
                }

                return new RuleCheck(CheckKind.NumericRange, Min: min, Max: max, Unit: unit);

            default:
                return null; // ReadEnum already said why.
        }
    }

    private static string? ReadFix(JsonElement item, RuleCheck? check, List<string> fatal)
    {
        if (!item.TryGetProperty("fix", out JsonElement f))
        {
            return null;
        }

        string? value = f.ValueKind == JsonValueKind.Object ? OptionalString(f, "value") : null;
        if (string.IsNullOrWhiteSpace(value))
        {
            fatal.Add("\"fix\" must be an object with a non-empty \"value\"");
            return null;
        }

        switch (check?.Kind)
        {
            case CheckKind.NumericRange:
                fatal.Add("a numericRange rule can't have a fix (a fixed number would hide real sizes)");
                return null;
            case CheckKind.AllowedValues when !check.Allowed!.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase):
                fatal.Add($"the fix value \"{value}\" is not one of the allowed values");
                return null;
            case CheckKind.Regex when !Regex.IsMatch(value, check.Pattern!, RegexOptions.CultureInvariant, RegexTimeout):
                fatal.Add($"the fix value \"{value}\" doesn't match the pattern");
                return null;
        }

        return value;
    }

    private static T? ReadEnum<T>(JsonElement element, string field, T? fallback, List<string> fatal)
        where T : struct, Enum
    {
        string? text = OptionalString(element, field);
        if (text is null)
        {
            if (fallback is null)
            {
                fatal.Add($"\"{field}\" is missing ({Choices<T>()})");
            }

            return fallback;
        }

        if (Enum.TryParse(text, ignoreCase: true, out T value) && !int.TryParse(text, out _))
        {
            return value;
        }

        fatal.Add($"\"{field}\" \"{text}\" is not one of {Choices<T>()}");
        return null;
    }

    private static string Choices<T>() where T : struct, Enum =>
        string.Join(", ", Enum.GetNames<T>().Select(n => char.ToLowerInvariant(n[0]) + n[1..]));

    private static string? OptionalString(JsonElement element, string field) =>
        element.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? OptionalNumber(JsonElement element, string field, List<string> fatal)
    {
        if (!element.TryGetProperty(field, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }

        fatal.Add($"\"{field}\" must be a number, not {value.GetRawText()}");
        return null;
    }

    private static bool IsCategoryName(string? text) =>
        text is { Length: > 4 } && text.StartsWith("OST_", StringComparison.Ordinal) && !text.Contains(' ');
}
