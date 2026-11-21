using System.Text.RegularExpressions;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>The outcome of <see cref="CitationCheck.Check"/>.</summary>
/// <param name="Ok">The answer cites at least one section, and every section and page it cites is in the retrieved chunks.</param>
/// <param name="Cited">Section numbers and pages the answer cites ("1011.5.2", "p. 33").</param>
/// <param name="Unknown">Those not found in the retrieved chunks.</param>
/// <param name="Text">The answer, or "Not found in the indexed codes." with the closest sections.</param>
/// <param name="Citations">The chunks behind the answer (the cited ones; when not found, the closest ones).</param>
public sealed record CitationResult(bool Ok, IReadOnlyList<string> Cited, IReadOnlyList<string> Unknown, string Text, IReadOnlyList<Citation> Citations);

/// <summary>
/// Confirms that each section an answer cites was retrieved (Step 5): a model that cites from memory, or makes a
/// section number up, gets "Not found in the indexed codes" with the closest sections instead. Pure.
/// </summary>
public static partial class CitationCheck
{
    public const string NotFound = "Not found in the indexed codes.";

    /// <summary>Closest sections listed with <see cref="NotFound"/>.</summary>
    public const int Closest = 3;

    public static CitationResult Check(string answer, IReadOnlyList<CodeChunk> hits)
    {
        List<string> sections = Sections(answer);
        List<string> pages = Pages(answer);
        var unknown = new List<string>();
        var cited = new List<CodeChunk>();
        foreach (string section in sections)
        {
            List<CodeChunk> found = hits.Where(h => Contains(h, section)).ToList();
            if (found.Count == 0)
            {
                unknown.Add(section);
            }

            cited.AddRange(found.Take(1));
        }

        IEnumerable<CodeChunk> pageScope = cited.Count > 0 ? cited : hits;
        foreach (string page in pages)
        {
            int n = int.Parse(page, System.Globalization.CultureInfo.InvariantCulture);
            if (!pageScope.Any(h => n >= h.PageStart && n <= h.PageEnd))
            {
                unknown.Add($"p. {page}");
            }
        }

        string[] all = [.. sections, .. pages.Select(p => $"p. {p}")];
        bool ok = sections.Count > 0 && unknown.Count == 0;
        return ok
            ? new CitationResult(true, all, [], answer, cited.DistinctBy(c => c.Id).Select(c => c.ToCitation()).ToList())
            : new CitationResult(false, all, unknown, NotFoundText(hits), hits.Take(Closest).Select(c => c.ToCitation()).ToList());
    }

    /// <summary>"Not found in the indexed codes. Closest sections: 2022 NYC Building Code §1011.5.2 (p. 33); …."</summary>
    public static string NotFoundText(IReadOnlyList<CodeChunk> hits) =>
        hits.Count == 0 ? NotFound : $"{NotFound} Closest sections: {string.Join("; ", hits.Take(Closest).Select(h => $"{h.Code} §{h.MainProvision} ({h.Pages})"))}.";

    /// <summary>Section numbers cited: "§1011.5.2", "Section 1011.5.2", "Sections 1011.5.2 and 1011.5.3", "BC 1011.5.2", "Table 1004.5", "§28-105.1".</summary>
    public static List<string> Sections(string answer)
    {
        var found = new List<string>();
        foreach (Match m in Cited().Matches(answer))
        {
            foreach (Match number in Number().Matches(m.Groups["list"].Value))
            {
                string value = number.Value.TrimEnd('.');
                if (!found.Contains(value, StringComparer.OrdinalIgnoreCase))
                {
                    found.Add(value);
                }
            }
        }

        return found;
    }

    private static List<string> Pages(string answer) =>
        PageCited().Matches(answer).Select(m => m.Groups["n"].Value).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The chunk holds the section: one of its provisions is it or under it, it is the chunk's section, or a table in its text.</summary>
    private static bool Contains(CodeChunk chunk, string section)
    {
        string s = section.StartsWith("28-", StringComparison.Ordinal) ? section : section.TrimStart('§');
        if (chunk.Provisions.Any(p => Same(p, s) || Normal(p).StartsWith(Normal(s) + ".", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        Match heading = SectionHeading().Match(chunk.Section);
        if (heading.Success && Same(heading.Groups["n"].Value, s))
        {
            return true;
        }

        return chunk.Text.Contains($"TABLE {s}", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Same(string a, string b) => string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>"§28-105.1" and "28-105.1" are one section.</summary>
    private static string Normal(string provision) => provision.TrimStart('§').Trim();

    private const string Num = @"(?:28-)?[A-Z]?\d{1,4}(?:\.\d+)*";

    [GeneratedRegex(@"(?:§§?\s*|\b(?:Sections?|Sec\.|Tables?|BC|FC|MC|PC|FGC|ECC)\s+(?:(?:BC|FC|MC|PC|FGC|ECC)\s+)?)(?<list>" + Num + @"(?:\s*(?:,|and|or|&|through|to)\s*§?\s*" + Num + ")*)")]
    private static partial Regex Cited();

    [GeneratedRegex(Num)]
    private static partial Regex Number();

    [GeneratedRegex(@"\b(?:p\.|pp\.|page|pages)\s*(?<n>\d{1,4})", RegexOptions.IgnoreCase)]
    private static partial Regex PageCited();

    [GeneratedRegex(@"(?<n>" + Num + @")\b")]
    private static partial Regex SectionHeading();
}
