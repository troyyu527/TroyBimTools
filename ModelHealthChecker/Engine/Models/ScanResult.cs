using System.Text.Json;
using System.Text.Json.Serialization;

namespace ModelHealthChecker.Engine.Models;

/// <summary>
/// The outcome of one scan, as written to JSON. The add-in's export and history and BIM Health Cloud's
/// dashboard read this same format; SchemaVersion changes whenever a field is renamed or removed.
/// </summary>
/// <param name="Scope">What was scanned: "model", "view: &lt;name&gt;" or "selection".</param>
public sealed record ScanResult(
    int SchemaVersion,
    string ModelTitle,
    string RevitVersion,
    string Scope,
    string RuleSetName,
    string RuleSetVersion,
    DateTime StartedUtc,
    long DurationMs,
    int ElementCount,
    double Score,
    SeverityCounts Counts,
    IReadOnlyList<Issue> Issues,
    IReadOnlyList<RuleProblem> RuleProblems)
{
    /// <summary>2: issues have no FixValue (the tool only checks, 2026-11-14).</summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>Builds the result of an evaluation: counts and score are computed here, never passed in.</summary>
    public static ScanResult From(string modelTitle, string revitVersion, string scope, RuleSet ruleSet,
        RuleEvaluation evaluation, IReadOnlyList<RuleProblem> loadProblems, int elementCount,
        DateTime startedUtc, long durationMs)
    {
        SeverityCounts counts = SeverityCounts.Of(evaluation.Issues);
        return new ScanResult(CurrentSchemaVersion, modelTitle, revitVersion, scope, ruleSet.Name, ruleSet.Version,
            startedUtc, durationMs, elementCount, HealthScore.Compute(elementCount, evaluation.Issues), counts,
            evaluation.Issues, loadProblems.Concat(evaluation.Problems).ToList());
    }
}

/// <summary>JSON format of ScanResult: camelCase names, enums as camelCase text ("critical", "outOfRange").</summary>
public static class ScanResultJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static string Serialize(ScanResult result) => JsonSerializer.Serialize(result, Options);

    /// <summary>Reads a scan result; throws JsonException for empty input or an unknown schema version.</summary>
    public static ScanResult Deserialize(string json)
    {
        ScanResult result = JsonSerializer.Deserialize<ScanResult>(json, Options)
                            ?? throw new JsonException("The scan result is empty.");
        if (result.SchemaVersion != ScanResult.CurrentSchemaVersion)
        {
            throw new JsonException(
                $"Scan result schema {result.SchemaVersion} is not supported (this version reads {ScanResult.CurrentSchemaVersion}).");
        }

        return result;
    }
}
