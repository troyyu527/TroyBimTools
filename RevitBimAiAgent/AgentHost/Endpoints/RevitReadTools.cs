using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>Our MCP server's read tools: each one forwards to the add-in over the pipe and returns what Revit reports.</summary>
[McpServerToolType]
public sealed class RevitReadTools(IRevitBridge revit)
{
    [McpServerTool(Name = ToolNames.GetRevitContext, Title = "Revit context", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("What is open in Revit now: the model's title, the active view's name and type, the view's level, and how many elements are selected.")]
    public async Task<RevitContext> GetRevitContext(CancellationToken cancellationToken) =>
        Read<RevitContext>(await Call(ToolNames.GetRevitContext, null, cancellationToken).ConfigureAwait(false));

    /// <summary>This class's tools bound to <paramref name="revit"/>, for any MCP server (HTTP, stdio or in-process).</summary>
    public static IReadOnlyList<McpServerTool> Create(IRevitBridge revit)
    {
        var target = new RevitReadTools(revit);
        return typeof(RevitReadTools).GetMethods()
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .Select(method => McpServerTool.Create(method, target))
            .ToList();
    }

    /// <summary>Errors meant for the user (Revit closed, busy, or the add-in refused) reach the client as the tool's error text.</summary>
    private async Task<JsonElement> Call(string tool, JsonElement? arguments, CancellationToken cancellationToken)
    {
        try
        {
            return await revit.CallAsync(tool, arguments, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is RevitUnavailableException or RevitToolException)
        {
            throw new McpException(ex.Message, ex);
        }
    }

    private static T Read<T>(JsonElement json) =>
        json.Deserialize<T>(PipeMessage.Json) ?? throw new McpException($"Revit returned no {typeof(T).Name}.");
}
