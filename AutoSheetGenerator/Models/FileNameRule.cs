using System.IO;

namespace AutoSheetGenerator.Models;

/// <summary>
/// Export file names from a rule such as "{Number}-{Name}" (F10). Tokens: {Number}, {Name}, {Revision}.
/// Characters Windows forbids in file names become "_"; names are trimmed, kept under 150 characters and
/// made unique (" (2)", " (3)"…), ignoring case as Windows does. Pure.
/// </summary>
public static class FileNameRule
{
    public const string Default = "{Number}-{Name}";

    private static readonly char[] Forbidden = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }).Distinct().ToArray();

    /// <summary>One sheet's file name (no extension).</summary>
    public static string Apply(string rule, string number, string name, string? revision)
    {
        string text = (string.IsNullOrWhiteSpace(rule) ? Default : rule)
            .Replace("{Number}", number, StringComparison.OrdinalIgnoreCase)
            .Replace("{Name}", name, StringComparison.OrdinalIgnoreCase)
            .Replace("{Revision}", revision ?? "", StringComparison.OrdinalIgnoreCase);
        string clean = new string(text.Select(c => Forbidden.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim().TrimEnd('.', ' ', '-', '_');
        if (clean.Length > 150)
        {
            clean = clean[..150].TrimEnd();
        }

        return clean.Length == 0 ? "sheet" : clean;
    }

    /// <summary>File names for the sheets in order, unique ignoring case.</summary>
    public static IReadOnlyList<string> ApplyAll(string rule, IEnumerable<(string Number, string Name, string? Revision)> sheets)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var (number, name, revision) in sheets)
        {
            string baseName = Apply(rule, number, name, revision), unique = baseName;
            for (int n = 2; !used.Add(unique); n++)
            {
                unique = $"{baseName} ({n})";
            }

            result.Add(unique);
        }

        return result;
    }
}

/// <summary>What to export: formats, whether PDFs are combined, and the combined file's name.</summary>
public sealed record ExportOptions(bool Pdf, bool Dwg, bool CombinePdf, string CombinedName);

/// <summary>One sheet to export and the file name (no extension) it gets.</summary>
public sealed record ExportItem(long SheetId, string Number, string FileName);

/// <summary>What an export wrote and what failed.</summary>
public sealed record ExportResult(IReadOnlyList<string> Files, IReadOnlyList<string> Failures)
{
    public string Summary => $"{Files.Count} file(s) written" + (Failures.Count > 0 ? $", {Failures.Count} failed (see the log)" : "");
}
