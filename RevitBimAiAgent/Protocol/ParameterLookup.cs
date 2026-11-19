using System.Text.RegularExpressions;

namespace RevitBimAiAgent.Protocol;

public enum LookupKind
{
    /// <summary>A BuiltInParameter (by its enum name): language independent, fastest.</summary>
    BuiltIn,

    /// <summary>A shared parameter by GUID: survives renaming.</summary>
    SharedGuid,

    /// <summary>The name as shown in Revit's Properties: the last resort.</summary>
    Name,
}

public readonly record struct LookupKey(LookupKind Kind, string Value);

/// <summary>
/// How a requested parameter name is looked up on an element: BuiltInParameter, then shared-parameter GUID, then
/// the name. The add-in tries the keys in order on the element, then on its type; the first one found wins.
/// </summary>
public static partial class ParameterLookup
{
    /// <summary>Names users and the model use → BuiltInParameter names (only unambiguous ones).</summary>
    public static readonly IReadOnlyDictionary<string, string> BuiltInByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Mark"] = "ALL_MODEL_MARK",
        ["Comments"] = "ALL_MODEL_INSTANCE_COMMENTS",
        ["Type Mark"] = "ALL_MODEL_TYPE_MARK",
        ["Type Comments"] = "ALL_MODEL_TYPE_COMMENTS",
        ["Description"] = "ALL_MODEL_DESCRIPTION",
        ["Base Constraint"] = "WALL_BASE_CONSTRAINT",
        ["Top Constraint"] = "WALL_HEIGHT_TYPE",
        ["Unconnected Height"] = "WALL_USER_HEIGHT_PARAM",
        ["Base Offset"] = "WALL_BASE_OFFSET",
        ["Length"] = "CURVE_ELEM_LENGTH",
        ["Area"] = "HOST_AREA_COMPUTED",
        ["Volume"] = "HOST_VOLUME_COMPUTED",
        ["Fire Rating"] = "FIRE_RATING",
        ["Function"] = "FUNCTION_PARAM",
        ["Phase Created"] = "PHASE_CREATED",
        ["Phase Demolished"] = "PHASE_DEMOLISHED",
    };

    /// <summary>Shared parameters the tools know by name (none yet; Step 6 adds the Health Checker's).</summary>
    public static readonly IReadOnlyDictionary<string, Guid> SharedByName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The keys to try for <paramref name="requested"/>, in order.</summary>
    public static IReadOnlyList<LookupKey> KeysFor(string requested)
    {
        string name = requested.Trim();
        var keys = new List<LookupKey>();
        if (BuiltInByName.TryGetValue(name, out string? builtIn))
        {
            keys.Add(new LookupKey(LookupKind.BuiltIn, builtIn));
            // Revit's own spelling for the name lookup, which is case-sensitive
            name = BuiltInByName.Keys.First(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
        }
        else if (BuiltInName().IsMatch(name))
        {
            keys.Add(new LookupKey(LookupKind.BuiltIn, name.ToUpperInvariant()));
        }

        if (Guid.TryParse(name, out Guid guid))
        {
            keys.Add(new LookupKey(LookupKind.SharedGuid, guid.ToString()));
            return keys;
        }

        if (SharedByName.TryGetValue(name, out Guid shared))
        {
            keys.Add(new LookupKey(LookupKind.SharedGuid, shared.ToString()));
        }

        keys.Add(new LookupKey(LookupKind.Name, name));
        return keys;
    }

    /// <summary>The first key <paramref name="tryGet"/> finds something for.</summary>
    public static T? FirstFound<T>(IEnumerable<LookupKey> keys, Func<LookupKey, T?> tryGet)
        where T : class
    {
        foreach (LookupKey key in keys)
        {
            if (tryGet(key) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>An enum-style name such as WALL_BASE_CONSTRAINT (capitals, digits, at least one underscore).</summary>
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$")]
    private static partial Regex BuiltInName();
}
