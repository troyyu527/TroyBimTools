using System.IO;
using System.Text.Json;

namespace ParameterSyncPro.Models;

/// <summary>
/// A saved choice of categories, parameters and Excel column names (F10), so the same export can be made
/// again. Parameters are stored by key, so a profile works in another Revit language.
/// </summary>
public sealed record MappingProfile(int SchemaVersion, string Name, IReadOnlyList<ProfileCategory> Categories)
{
    public const int CurrentSchema = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static MappingProfile FromJson(string json)
    {
        MappingProfile profile = JsonSerializer.Deserialize<MappingProfile>(json, Options)
            ?? throw new InvalidDataException("The profile is empty.");
        if (profile.SchemaVersion != CurrentSchema)
        {
            throw new InvalidDataException($"Profile schema {profile.SchemaVersion}; this version reads schema {CurrentSchema}.");
        }

        return profile;
    }

    /// <summary>
    /// Matches one category's saved parameters against the parameters the model has now: the ones found
    /// (with their saved column names) and the keys that are gone, to report rather than fail on.
    /// </summary>
    public static (IReadOnlyList<(ParameterInfo Parameter, string? ExcelColumn)> Found, IReadOnlyList<string> Missing) Match(
        ProfileCategory saved, IReadOnlyList<ParameterInfo> catalog)
    {
        var found = new List<(ParameterInfo, string?)>();
        var missing = new List<string>();
        foreach (ProfileParameter p in saved.Parameters)
        {
            ParameterInfo? match = catalog.FirstOrDefault(c => c.Key == p.Key && c.IsType == p.IsType);
            if (match is null)
            {
                missing.Add($"{saved.BuiltInCategory}: {p.Name} ({p.Key})");
            }
            else
            {
                found.Add((match, p.ExcelColumn));
            }
        }

        return (found, missing);
    }
}

/// <summary>A category in a profile and its chosen parameters.</summary>
public sealed record ProfileCategory(string BuiltInCategory, string Name, IReadOnlyList<ProfileParameter> Parameters);

/// <summary>A chosen parameter by key (the name is kept for messages) and its Excel column name, if renamed.</summary>
public sealed record ProfileParameter(string Key, bool IsType, string Name, string? ExcelColumn);
