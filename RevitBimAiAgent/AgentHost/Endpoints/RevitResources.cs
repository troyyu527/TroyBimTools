using System.ComponentModel;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>Our MCP server's resources: the open model as JSON documents an MCP client can read (and attach) without a tool call.</summary>
[McpServerResourceType]
public sealed class RevitResources(IRevitBridge revit)
{
    public const string SummaryUri = "revit://model/summary";
    public const string LevelsUri = "revit://levels";
    public const string GridsUri = "revit://grids";
    public const string SelectionUri = "revit://selection";

    private readonly RevitCalls _calls = new(revit);

    [McpServerResource(UriTemplate = SummaryUri, Name = "model_summary", Title = "Model summary", MimeType = "application/json")]
    [Description("The open model's title and element counts per model category.")]
    public Task<string> ModelSummary(CancellationToken cancellationToken) => _calls.Json(ToolNames.GetModelSummary, cancellationToken);

    [McpServerResource(UriTemplate = LevelsUri, Name = "levels", Title = "Levels", MimeType = "application/json")]
    [Description("The model's levels with elevations.")]
    public Task<string> Levels(CancellationToken cancellationToken) => _calls.Json(ToolNames.ListLevels, cancellationToken);

    [McpServerResource(UriTemplate = GridsUri, Name = "grids", Title = "Grids", MimeType = "application/json")]
    [Description("The model's grid lines with their end points in millimetres.")]
    public Task<string> Grids(CancellationToken cancellationToken) => _calls.Json(ToolNames.ListGrids, cancellationToken);

    [McpServerResource(UriTemplate = SelectionUri, Name = "selection", Title = "Selection", MimeType = "application/json")]
    [Description("The elements selected in Revit now.")]
    public Task<string> Selection(CancellationToken cancellationToken) => _calls.Json(ToolNames.GetSelection, cancellationToken);
}
