using System.IO.Pipelines;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>
/// Our MCP server and a client connected to it inside this process, over in-memory streams. The agent loop
/// calls tools through this client, so every chat goes through the same MCP server outside clients use.
/// </summary>
public sealed class InProcessMcp : IAsyncDisposable
{
    private readonly McpServer _server;
    private readonly Task _serverRun;
    private readonly CancellationTokenSource _stop;

    private InProcessMcp(McpServer server, Task serverRun, CancellationTokenSource stop, McpClient client)
    {
        _server = server;
        _serverRun = serverRun;
        _stop = stop;
        Client = client;
    }

    public McpClient Client { get; }

    /// <summary>The name and version our MCP server reports, here and over HTTP and stdio.</summary>
    public static Implementation ServerInfo { get; } = new() { Name = "revit-bim-ai-agent", Title = "Revit BIM AI Agent", Version = "0.1.0" };

    public static Task<InProcessMcp> StartAsync(IEnumerable<McpServerTool> tools, CancellationToken cancellationToken) =>
        StartAsync(tools, [], cancellationToken);

    public static Task<InProcessMcp> StartAsync(IEnumerable<McpServerTool> tools, IEnumerable<McpServerResource> resources, CancellationToken cancellationToken) =>
        StartAsync(tools, resources, [], cancellationToken);

    public static async Task<InProcessMcp> StartAsync(IEnumerable<McpServerTool> tools, IEnumerable<McpServerResource> resources, IEnumerable<McpServerPrompt> prompts, CancellationToken cancellationToken)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        var options = new McpServerOptions { ServerInfo = ServerInfo, ToolCollection = [] };
        foreach (McpServerTool tool in tools)
        {
            options.ToolCollection.Add(tool);
        }

        foreach (McpServerResource resource in resources)
        {
            (options.ResourceCollection ??= []).Add(resource);
        }

        foreach (McpServerPrompt prompt in prompts)
        {
            (options.PromptCollection ??= []).Add(prompt);
        }

        var stop = new CancellationTokenSource();
        McpServer server = McpServer.Create(new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()), options);
        Task run = server.RunAsync(stop.Token);
        McpClient client = await McpClient.CreateAsync(
            new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), cancellationToken: cancellationToken).ConfigureAwait(false);
        return new InProcessMcp(server, run, stop, client);
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync().ConfigureAwait(false);
        await _stop.CancelAsync().ConfigureAwait(false);
        try
        {
            await _serverRun.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        await _server.DisposeAsync().ConfigureAwait(false);
        _stop.Dispose();
    }
}
