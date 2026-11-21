namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>Narrows a search: <see cref="Code"/> is part of a code's name ("Building Code", "Fire Code"); <see cref="Discipline"/> as in the chunks ("fire", "energy").</summary>
public sealed record CodeFilter(string? Code = null, string? Discipline = null)
{
    public bool Allows(CodeChunk chunk) =>
        (string.IsNullOrWhiteSpace(Code) || chunk.Code.Contains(Code.Trim(), StringComparison.OrdinalIgnoreCase)
            || string.Equals(Protocol.CodeAbbreviation.Of(chunk.Code), Code.Trim(), StringComparison.OrdinalIgnoreCase))
        && (string.IsNullOrWhiteSpace(Discipline) || chunk.Discipline.Contains(Discipline.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>How a search ranks: keyword (FTS5 BM25), vector (cosine of embeddings), or both fused (<see cref="RankFusion"/>).</summary>
public enum SearchMode
{
    Hybrid,
    Keyword,
    Vector,
}

/// <summary>A retrieved chunk as search_code returns it.</summary>
/// <param name="Cite">How to cite it: "2022 NYC Building Code §1011.5.2, p. 33".</param>
public sealed record CodeSearchHit(string Id, string Code, string Section, IReadOnlyList<string> Provisions, int PageStart, int PageEnd, string Source, string Cite, string Text)
{
    public static CodeSearchHit Of(CodeChunk c) =>
        new(c.Id, c.Code, c.Section, c.Provisions, c.PageStart, c.PageEnd, c.Source, $"{c.Code} §{c.MainProvision}, {c.Pages}", c.Body);

    /// <summary>Back to a chunk, for <see cref="CitationCheck"/> (the body stands for the text).</summary>
    public CodeChunk ToChunk() => new(Id, "", Code, "", "", Section, Provisions, PageStart, PageEnd, Source, "", Text);
}

/// <summary>What search_code returns.</summary>
public sealed record CodeSearchResult(string Query, IReadOnlyList<CodeSearchHit> Hits, string Note)
{
    public const string HowToCite =
        "Answer only from these chunks. Cite each requirement with its code, section and page as given in \"cite\" " +
        "(e.g. 2022 NYC Building Code §1011.5.2, p. 33). If they don't answer the question, say it is not found in the indexed codes.";

    public const string NothingFound = "Nothing in the indexed codes matches. Say it is not found in the indexed codes.";
}
