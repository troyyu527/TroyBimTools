using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Models;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>
/// The code index for the MCP endpoints: opened on first use from <see cref="Path"/>; a missing index is an error that
/// says how to build it.
/// </summary>
public sealed class CodeLibrary(string path, Func<string, IEmbedder>? embedderFor = null) : IDisposable
{
    private readonly Lazy<CodeIndex?> _index = new(() => CodeIndex.Open(path, embedderFor));

    public string Path { get; } = path;

    /// <summary>A library over an index already open (tests).</summary>
    public static CodeLibrary Of(CodeIndex index) => new(index);

    private CodeLibrary(CodeIndex index)
        : this("")
    {
        _index = new Lazy<CodeIndex?>(index);
    }

    public string MissingText =>
        $"The building-code index isn't built (looked for {Path}). Build it once with: RevitBimAiAgent.AgentHost --build-index <chunks.jsonl>.";

    public CodeIndex Index => _index.Value ?? throw new McpException(MissingText);

    public void Dispose()
    {
        if (_index.IsValueCreated)
        {
            _index.Value?.Dispose();
        }
    }
}

/// <summary>Our MCP server's building-code tool: hybrid search of the local index of NYC and NYS codes (Step 5).</summary>
[McpServerToolType]
public sealed class CodeTools(CodeLibrary library)
{
    [McpServerTool(Name = ToolNames.SearchCode, Title = "Search the building codes", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Searches the local index of the New York City construction codes (2022 Building, Fire, Mechanical, Plumbing, Fuel Gas, " +
        "Administrative Code Title 28; 2025 Energy Conservation Code), the NYS Uniform Code rules and NYC BIM/CAD standards. " +
        "Returns the 6 best chunks with the citation to use for each.")]
    public async Task<CodeSearchResult> SearchCode(
        [Description("What to look for, in words: \"maximum riser height for a stair\", or a section number \"1011.5.2\".")] string query,
        [Description("Only one code, e.g. \"Building Code\", \"Fire Code\", \"Energy\" (part of its name).")] string? code = null,
        [Description("Only one discipline: architecture, fire, mechanical, plumbing, fuel-gas, energy, administration, bim-cad.")] string? discipline = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new McpException("Give the query: what the code should say something about.");
        }

        var filter = new CodeFilter(code, discipline);
        CodeSearch search = await library.Index.SearchAsync(query, filter, cancellationToken: cancellationToken).ConfigureAwait(false);
        string? widened = null;
        // qwen3:8b adds code and discipline filters of its own; "Building" with "administration" matches nothing (Step 5 probe)
        if (search.Hits.Count == 0 && (!string.IsNullOrWhiteSpace(code) || !string.IsNullOrWhiteSpace(discipline)))
        {
            search = await library.Index.SearchAsync(query, cancellationToken: cancellationToken).ConfigureAwait(false);
            widened = $"Nothing matched code \"{code}\" / discipline \"{discipline}\", so all indexed codes were searched.";
        }

        string note = search.Hits.Count == 0 ? CodeSearchResult.NothingFound : CodeSearchResult.HowToCite;
        string[] extra = [.. new[] { widened, search.Warning }.OfType<string>()];
        return new CodeSearchResult(query, search.Hits.Select(CodeSearchHit.Of).ToList(), string.Join(" ", [note, .. extra]));
    }
}

/// <summary>Our MCP server's code resource: a section's text by number.</summary>
[McpServerResourceType]
public sealed class CodeResources(CodeLibrary library)
{
    public const string SectionUri = "code://section/{number}";

    [McpServerResource(UriTemplate = SectionUri, Name = "code_section", Title = "Code section", MimeType = "application/json")]
    [Description("The chunks of a code section or provision by number (\"1011.5.2\", \"1011\", \"28-105.1\"), with code, pages and source.")]
    public string Section(string number)
    {
        IReadOnlyList<CodeChunk> chunks = library.Index.Section(Uri.UnescapeDataString(number));
        if (chunks.Count == 0)
        {
            throw new McpException($"No section {number} in the indexed codes.");
        }

        return JsonSerializer.Serialize(chunks.Take(20).Select(CodeSearchHit.Of), McpJson.Results);
    }
}

/// <summary>Our MCP server's prompt for code sections.</summary>
[McpServerPromptType]
public sealed class CodePrompts
{
    [McpServerPrompt(Name = "explain_code_section", Title = "Explain a code section")]
    [Description("Asks for a plain explanation of one section of the indexed NYC codes, cited with code, section and page.")]
    public static ChatMessage ExplainCodeSection([Description("The section or provision number, e.g. \"1011.5.2\".")] string number) =>
        new(ChatRole.User,
            $"Explain section {number} of the indexed New York City codes in plain words: what it requires, the numbers and " +
            $"units, and the exceptions. First call {ToolNames.SearchCode} with \"{number}\" (or read the resource code://section/{number}). " +
            "Answer only from what it returns and cite the code, section and page. If it isn't there, say it is not found in the indexed codes.");
}
