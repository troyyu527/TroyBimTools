using System.Text.Json;
using System.Text.Json.Serialization;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>
/// One chunk of a code document from <c>chunks.jsonl</c> (bim_code_rag's preprocess.py): its text starts with a context
/// line ("New York City · 2022 NYC Building Code · Ch 10 … · §1011.5.2 Riser height and tread depth · p. 33").
/// </summary>
public sealed record CodeChunk(
    string Id,
    string Jurisdiction,
    string Code,
    string Discipline,
    string Chapter,
    string Section,
    IReadOnlyList<string> Provisions,
    int PageStart,
    int PageEnd,
    string SourceFile,
    string SourceUrl,
    string Text)
{
    /// <summary>"p. 33" or "p. 65–66".</summary>
    public string Pages => PageStart <= 0 ? "not indexed" : PageEnd > PageStart ? $"p. {PageStart}–{PageEnd}" : $"p. {PageStart}";

    /// <summary>The PDF's file name.</summary>
    public string Source => Path.GetFileName(SourceFile);

    /// <summary>The text without its context line (the fields carry it).</summary>
    public string Body
    {
        get
        {
            int end = Text.IndexOf('\n');
            return end < 0 ? Text : Text[(end + 1)..].TrimStart();
        }
    }

    /// <summary>The first provision ("1011.5.2"), or the section heading for chunks without numbered provisions.</summary>
    public string MainProvision => Provisions.Count > 0 ? Provisions[0] : Section;

    public Citation ToCitation() => new(Code, MainProvision, Pages, Source, Body, Id);
}

/// <summary>Reads <c>chunks.jsonl</c>.</summary>
public static class ChunkFile
{
    public static IEnumerable<CodeChunk> Read(string path)
    {
        int line = 0;
        foreach (string text in File.ReadLines(path))
        {
            line++;
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            Row row = JsonSerializer.Deserialize<Row>(text, Json) ?? throw new InvalidDataException($"{path}, line {line}: not a chunk.");
            if (string.IsNullOrEmpty(row.Id) || string.IsNullOrEmpty(row.Text) || row.Metadata is null)
            {
                throw new InvalidDataException($"{path}, line {line}: a chunk needs id, text and metadata.");
            }

            Meta m = row.Metadata;
            yield return new CodeChunk(row.Id, m.Jurisdiction ?? "", m.Code ?? "", m.Discipline ?? "", m.Chapter ?? "", m.Section ?? row.Section ?? "",
                m.Provisions ?? [], m.PageStart, m.PageEnd == 0 ? m.PageStart : m.PageEnd, m.SourceFile ?? "", m.SourceUrl ?? "", row.Text);
        }
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record Row(string Id, string? Section, string Text, Meta? Metadata);

    private sealed record Meta(
        string? Jurisdiction,
        string? Code,
        string? Discipline,
        string? Chapter,
        string? Section,
        string[]? Provisions,
        [property: JsonPropertyName("page_start")] int PageStart,
        [property: JsonPropertyName("page_end")] int PageEnd,
        [property: JsonPropertyName("source_file")] string? SourceFile,
        [property: JsonPropertyName("source_url")] string? SourceUrl);
}
