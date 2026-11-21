namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>
/// The host's command line: <c>--version</c>; <c>--pane &lt;pipe&gt; [--model m]</c> (started by the add-in);
/// <c>--http [--port n] [--pipe p]</c> and <c>--stdio [--pipe p]</c> (our MCP server for outside clients);
/// <c>--build-index &lt;chunks.jsonl&gt; [--embed-models a,b]</c> (the code index, once). Every mode but
/// <c>--version</c> takes <c>--index &lt;path&gt;</c> for an index elsewhere than the default.
/// </summary>
public sealed record HostCommand(
    string Mode,
    string? Pipe = null,
    string? Model = null,
    int Port = HostCommand.DefaultPort,
    string? Chunks = null,
    string? Index = null,
    IReadOnlyList<string>? EmbedModels = null)
{
    public const string Version = "version";
    public const string Pane = "pane";
    public const string Http = "http";
    public const string Stdio = "stdio";
    public const string BuildIndex = "build-index";

    /// <summary>MCP over HTTP: http://127.0.0.1:5281/mcp.</summary>
    public const int DefaultPort = 5281;

    /// <summary>The embedding model the index is built with by default (Q5.1: chosen by the retrieval check in Step 5).</summary>
    public const string DefaultEmbedModel = "nomic-embed-text:latest";

    public const string Usage =
        "Usage: RevitBimAiAgent.AgentHost --version | --pane <pipe> [--model <name>] | --http [--port <n>] [--pipe <name>] | --stdio [--pipe <name>] " +
        "| --build-index <chunks.jsonl> [--embed-models <a,b>]; all but --version take [--index <path>]";

    /// <summary>The embedding models to build with: those given, else the default.</summary>
    public IReadOnlyList<string> EmbedModelsOrDefault => EmbedModels is { Count: > 0 } given ? given : [DefaultEmbedModel];

    /// <summary>The command, or null when the arguments don't make one (print <see cref="Usage"/>).</summary>
    public static HostCommand? Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            return null;
        }

        string mode = args[0] switch
        {
            "--version" => Version,
            "--pane" => Pane,
            "--http" => Http,
            "--stdio" => Stdio,
            "--build-index" => BuildIndex,
            _ => "",
        };
        if (mode == "")
        {
            return null;
        }

        int i = 1;
        string? pipe = null, chunks = null;
        if (mode is Pane or BuildIndex)
        {
            if (args.Count < 2 || args[1].StartsWith("--", StringComparison.Ordinal))
            {
                return null;
            }

            if (mode == Pane)
            {
                pipe = args[1];
            }
            else
            {
                chunks = args[1];
            }

            i = 2;
        }

        string? model = null, index = null;
        string[]? embedModels = null;
        int port = DefaultPort;
        for (; i < args.Count; i += 2)
        {
            if (i + 1 >= args.Count)
            {
                return null;
            }

            string value = args[i + 1];
            switch (args[i])
            {
                case "--model" when mode == Pane:
                    model = value;
                    break;
                case "--pipe" when mode is Http or Stdio:
                    pipe = value;
                    break;
                case "--port" when mode == Http && int.TryParse(value, out int n) && n is > 0 and < 65536:
                    port = n;
                    break;
                case "--index" when mode != Version:
                    index = value;
                    break;
                case "--embed-models" when mode == BuildIndex:
                    embedModels = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (embedModels.Length == 0)
                    {
                        return null;
                    }

                    break;
                default:
                    return null;
            }
        }

        return mode == Version && args.Count > 1 ? null : new HostCommand(mode, pipe, model, port, chunks, index, embedModels);
    }
}
