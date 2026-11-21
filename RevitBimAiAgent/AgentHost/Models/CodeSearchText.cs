using System.Text.RegularExpressions;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>Turns a question into an FTS5 query: its meaningful words OR-ed (BM25 ranks them), section numbers as phrases. Pure.</summary>
public static partial class FtsQuery
{
    private static readonly HashSet<string> Stopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "of", "to", "in", "on", "at", "for", "by", "with", "from", "as", "is", "are", "be",
        "was", "were", "it", "its", "this", "that", "these", "those", "there", "what", "which", "who", "whom", "when",
        "where", "why", "how", "do", "does", "did", "can", "could", "should", "would", "will", "shall", "may", "must",
        "i", "we", "you", "my", "our", "your", "me", "us", "about", "any", "all", "some", "per", "than", "then", "if",
        "into", "under", "over", "not", "no", "yes", "tell", "say", "says", "according", "nyc", "new", "york", "city",
        "code", "codes", "requirement", "requirements", "required", "require", "requires", "rule", "rules", "allowed",
    };

    /// <summary>The FTS5 MATCH expression, or null when the question has no searchable word.</summary>
    public static string? From(string question)
    {
        var terms = new List<string>();
        foreach (Match m in Term().Matches(question))
        {
            string term = m.Value;
            bool number = char.IsDigit(term[^1]);
            if ((!number && (term.Length < 2 || Stopwords.Contains(term))) || terms.Contains(term, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            // A quoted string is a phrase: "1011.5.2" matches the tokens 1011 5 2 in a row
            terms.Add(term);
        }

        return terms.Count == 0 ? null : string.Join(" OR ", terms.Select(t => $"\"{t}\""));
    }

    [GeneratedRegex(@"[A-Za-z]+|\d+(?:[.\-]\d+)*")]
    private static partial Regex Term();
}

/// <summary>
/// What an embedding model expects in front of the text: nomic-embed-text was trained with task prefixes, BGE with an
/// instruction in front of queries only. Pure.
/// </summary>
public sealed record EmbeddingProfile(string QueryPrefix, string DocumentPrefix)
{
    public const string BgeQueryInstruction = "Represent this sentence for searching relevant passages: ";

    public static EmbeddingProfile For(string model) => model.ToLowerInvariant() switch
    {
        var m when m.Contains("nomic") => new("search_query: ", "search_document: "),
        var m when m.Contains("bge") => new(BgeQueryInstruction, ""),
        _ => new("", ""),
    };
}
