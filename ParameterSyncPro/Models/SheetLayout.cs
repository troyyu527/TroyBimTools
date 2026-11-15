namespace ParameterSyncPro.Models;

/// <summary>
/// The workbook's fixed layout, shared by export and import: row 1 headers the user sees, row 2 the hidden
/// column ids, data from row 3; the first four columns are the keys. Pure, so it is tested without Excel.
/// </summary>
public static class SheetLayout
{
    public const int HeaderRow = 1;
    public const int IdRow = 2;
    public const int FirstDataRow = 3;

    /// <summary>The key columns, in order, with their ids in the hidden row.</summary>
    public static readonly IReadOnlyList<(string Header, string Id)> KeyColumns = new[]
    {
        ("UniqueId", "KEY:UniqueId"),
        ("ElementId", "KEY:ElementId"),
        ("Family", "KEY:Family"),
        ("Type", "KEY:Type"),
    };

    public static int FirstParameterColumn => KeyColumns.Count + 1;

    /// <summary>Prefix of the signature cell written at the end of the id row.</summary>
    public const string SignaturePrefix = "SIG:";

    /// <summary>Whether an id-row cell is one the export wrote: a key column or a parameter column.</summary>
    public static bool IsExportedId(string? id) =>
        id is not null && (id.StartsWith("KEY:", StringComparison.Ordinal) || ParseColumnId(id) is not null);

    /// <summary>
    /// The signature of a sheet's id row: a hash of its ids in sorted order, so moving columns keeps it valid
    /// while editing, adding or removing an id breaks it. It catches a hand-edited id row (which could point a
    /// column at another parameter); it is not protection against someone who recomputes it on purpose.
    /// </summary>
    public static string Signature(IEnumerable<string> ids)
    {
        string joined = string.Join("\n", ids.Where(IsExportedId).OrderBy(i => i, StringComparer.Ordinal));
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(joined));
        return SignaturePrefix + Convert.ToHexString(hash, 0, 8);
    }

    /// <summary>"I|&lt;key&gt;" for an instance parameter, "T|&lt;key&gt;" for a type parameter.</summary>
    public static string ColumnId(string parameterKey, bool isType) => (isType ? "T|" : "I|") + parameterKey;

    /// <summary>Reads a column id back; null if the text isn't one (a column the user added).</summary>
    public static (string Key, bool IsType)? ParseColumnId(string? id) =>
        id is { Length: > 2 } && (id.StartsWith("I|", StringComparison.Ordinal) || id.StartsWith("T|", StringComparison.Ordinal))
            ? (id[2..], id[0] == 'T')
            : null;

    /// <summary>
    /// A valid, unique worksheet name: Excel allows 31 characters and none of : \ / ? * [ ].
    /// </summary>
    public static string SheetName(string categoryName, ISet<string> used)
    {
        string clean = new string(categoryName.Select(c => ":\\/?*[]".Contains(c) ? '_' : c).ToArray()).Trim('\'', ' ');
        clean = clean.Length == 0 ? "Sheet" : clean;
        string name = clean.Length > 31 ? clean[..31] : clean;
        for (int n = 2; used.Contains(name); n++)
        {
            string suffix = $" ({n})";
            name = (clean.Length > 31 - suffix.Length ? clean[..(31 - suffix.Length)] : clean) + suffix;
        }

        used.Add(name);
        return name;
    }
}
