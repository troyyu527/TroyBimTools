namespace ParameterSyncPro.Models;

/// <summary>
/// A parameter's language-independent identity (N4): "BIP:&lt;BuiltInParameter&gt;", "SP:&lt;shared GUID&gt;", or
/// "NAME:&lt;name&gt;" as the last fallback. Excel's hidden ID row and the fact snapshots use it.
/// </summary>
public static class ParamKey
{
    public const string BuiltInPrefix = "BIP:";
    public const string SharedPrefix = "SP:";
    public const string NamePrefix = "NAME:";

    /// <summary>The best key available: built-in first, then shared GUID, then the name.</summary>
    public static string For(string? builtInParameter, Guid? sharedGuid, string name)
    {
        if (!string.IsNullOrEmpty(builtInParameter) && builtInParameter != "INVALID")
        {
            return BuiltInPrefix + builtInParameter;
        }

        return sharedGuid is { } guid && guid != Guid.Empty ? SharedPrefix + guid.ToString("D") : NamePrefix + name;
    }

    /// <summary>Which kind of key it is: "BIP", "SP" or "NAME"; null if it isn't a key.</summary>
    public static string? KindOf(string key) =>
        key.StartsWith(BuiltInPrefix, StringComparison.Ordinal) ? "BIP"
        : key.StartsWith(SharedPrefix, StringComparison.Ordinal) ? "SP"
        : key.StartsWith(NamePrefix, StringComparison.Ordinal) ? "NAME"
        : null;
}
