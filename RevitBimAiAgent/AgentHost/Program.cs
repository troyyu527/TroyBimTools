using System.Reflection;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Endpoints;
using RevitBimAiAgent.AgentHost.Models;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost;

/// <summary>Entry point of the Agent Host: reads the command line, creates the services and starts the requested mode.</summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        HostCommand? command = HostCommand.Parse(args);
        switch (command?.Mode)
        {
            case HostCommand.Version:
                Console.WriteLine(VersionText());
                return 0;
            case HostCommand.Pane:
                return await RunPaneAsync(command.Pipe!, command.Model ?? ChatClientFactory.DefaultModel).ConfigureAwait(false);
            case HostCommand.Http:
                return await RunHttpAsync(command).ConfigureAwait(false);
            case HostCommand.Stdio:
                return await RunStdioAsync(command).ConfigureAwait(false);
            default:
                Console.Error.WriteLine(HostCommand.Usage);
                return 2;
        }
    }

    /// <summary>"Revit BIM AI Agent host 0.1.0 (protocol 1)".</summary>
    internal static string VersionText()
    {
        string version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        int plus = version.IndexOf('+');
        return $"Revit BIM AI Agent host {(plus < 0 ? version : version[..plus])} (protocol {ProtocolInfo.Version})";
    }

    /// <summary>The pane's host: started by the add-in, answers the pane's chat, exits when Revit closes the pipe.</summary>
    private static async Task<int> RunPaneAsync(string pipe, string model)
    {
        HostLog log = HostLog.ForThisProcess(HostCommand.Pane);
        log.Info($"{VersionText()}; pipe {pipe}; model {model}");
        try
        {
            await using RevitBridge revit = RevitBridge.ForPipe(pipe, HostRoles.Pane, log);
            // Ready to answer before connecting: the pane shows "Agent ready" (and may send a question) on connect
            await using InProcessMcp mcp = await InProcessMcp.StartAsync(RevitMcp.Tools(revit), RevitMcp.Resources(revit), CancellationToken.None).ConfigureAwait(false);
            IList<McpClientTool> tools = await mcp.Client.ListToolsAsync().ConfigureAwait(false);
            log.Info($"MCP tools: {string.Join(", ", tools.Select(t => t.Name))}");
            using var models = new OllamaModels();
            var trace = TraceLog.ForThisProcess();
            using var agent = new PaneAgent(revit, [.. tools], model, ChatClientFactory.Create, models, trace, log);
            log.Info($"Trace: {trace.FilePath}");
            // Load the model while the user types the first question (it took 12 s cold in Step 1)
            agent.Preload();
            revit.ChatHandler = agent.RunAsync;
            revit.ModelsHandler = agent.ModelsAsync;
            await revit.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
            await revit.Disconnected.ConfigureAwait(false);
            log.Info("Revit closed the pipe; exiting");
            return 0;
        }
        catch (Exception ex)
        {
            log.Error("Pane host failed", ex);
            return 1;
        }
    }

    /// <summary>Our MCP server over HTTP on 127.0.0.1 only (MCP Inspector and other local clients).</summary>
    private static async Task<int> RunHttpAsync(HostCommand command)
    {
        HostLog log = HostLog.ForThisProcess(HostCommand.Http);
        var url = new Uri($"http://127.0.0.1:{command.Port}");
        LoopbackHttp.EnsureLoopback(url);
        await using RevitBridge revit = Bridge(command, log);
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url.ToString());
        builder.Logging.ClearProviders();
        builder.Services.AddMcpServer(options => options.ServerInfo = InProcessMcp.ServerInfo)
            .WithHttpTransport()
            .WithTools(RevitMcp.Tools(revit))
            .WithResources(RevitMcp.Resources(revit));
        WebApplication app = builder.Build();
        app.MapMcp("/mcp");
        log.Info($"{VersionText()}; MCP over HTTP at {url}mcp");
        Console.Error.WriteLine($"MCP server: {url}mcp (Ctrl+C stops it)");
        try
        {
            await app.RunAsync().ConfigureAwait(false);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
        {
            // Found in Step 3: Windows Defender held port 5282 for an outgoing connection (access denied); a port in
            // use comes as an IOException. Either way the host died without a word in its log.
            string message = $"Port {command.Port} can't be used ({ex.Message}). Choose another with --port.";
            log.Error(message, ex);
            Console.Error.WriteLine(message);
            return 1;
        }
    }

    /// <summary>Our MCP server over stdio, for a client that starts this host itself. Nothing else may write to stdout.</summary>
    private static async Task<int> RunStdioAsync(HostCommand command)
    {
        HostLog log = HostLog.ForThisProcess(HostCommand.Stdio);
        await using RevitBridge revit = Bridge(command, log);
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddMcpServer(options => options.ServerInfo = InProcessMcp.ServerInfo)
            .WithStdioServerTransport()
            .WithTools(RevitMcp.Tools(revit))
            .WithResources(RevitMcp.Resources(revit));
        log.Info($"{VersionText()}; MCP over stdio");
        await builder.Build().RunAsync().ConfigureAwait(false);
        return 0;
    }

    /// <summary>The named pipe, or whichever Revit with the add-in is running when a tool is first called.</summary>
    private static RevitBridge Bridge(HostCommand command, HostLog log) =>
        command.Pipe is { } pipe ? RevitBridge.ForPipe(pipe, HostRoles.Mcp, log) : RevitBridge.ForRunningRevit(HostRoles.Mcp, log);
}
