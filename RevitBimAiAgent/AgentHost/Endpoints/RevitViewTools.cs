using System.ComponentModel;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>Our MCP server's view tools: they change what the user sees (selection, zoom, temporary isolation), never the model.</summary>
[McpServerToolType]
public sealed class RevitViewTools(IRevitBridge revit)
{
    private readonly RevitCalls _calls = new(revit);

    [McpServerTool(Name = ToolNames.SelectElements, Title = "Select elements", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Selects these elements in Revit (replacing the selection), so the user can see or act on them.")]
    public Task<ViewActionResult> SelectElements(
        [Description("Element ids.")] long[] ids,
        CancellationToken cancellationToken = default) =>
        _calls.Call<ViewActionResult>(ToolNames.SelectElements, new ElementIdsArgs(ids), cancellationToken);

    [McpServerTool(Name = ToolNames.ZoomTo, Title = "Zoom to elements", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Zooms the active view to these elements.")]
    public Task<ViewActionResult> ZoomTo(
        [Description("Element ids.")] long[] ids,
        CancellationToken cancellationToken = default) =>
        _calls.Call<ViewActionResult>(ToolNames.ZoomTo, new ElementIdsArgs(ids), cancellationToken);

    [McpServerTool(Name = ToolNames.IsolateTemporary, Title = "Isolate temporarily", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Temporarily isolates these elements in the active view (everything else hidden; not saved with the model). Undo with reset_isolation.")]
    public Task<ViewActionResult> IsolateTemporary(
        [Description("Element ids.")] long[] ids,
        CancellationToken cancellationToken = default) =>
        _calls.Call<ViewActionResult>(ToolNames.IsolateTemporary, new ElementIdsArgs(ids), cancellationToken);

    [McpServerTool(Name = ToolNames.ResetIsolation, Title = "Reset isolation", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Ends the temporary hide/isolate in the active view: everything shows again.")]
    public Task<ViewActionResult> ResetIsolation(CancellationToken cancellationToken) =>
        _calls.Call<ViewActionResult>(ToolNames.ResetIsolation, null, cancellationToken);
}
