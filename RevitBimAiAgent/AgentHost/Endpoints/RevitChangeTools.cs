using System.ComponentModel;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>
/// Our MCP server's change tools. None of them changes the model: each makes a plan that Revit's BIM AI Agent pane
/// previews (also in the view) and the user applies with Apply as one undo step, or cancels (F4, F10). Grids, levels,
/// types and units are resolved in Revit by code.
/// </summary>
[McpServerToolType]
public sealed class RevitChangeTools(IRevitBridge revit)
{
    private const string WaitsForApply = " Nothing changes until the user clicks Apply in Revit's BIM AI Agent pane; the result says the plan's id.";

    private readonly RevitCalls _calls = new(revit);

    [McpServerTool(Name = ToolNames.SetParameter, Title = "Plan a parameter change", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Plans setting one parameter to a value on elements (by id) or on the current selection." + WaitsForApply)]
    public Task<PlanProposal> SetParameter(
        [Description("The parameter's name, e.g. \"Fire Rating\", \"Mark\", \"Comments\".")] string parameter,
        [Description("The new value as the user said it, with its unit if it has one: \"1 HR\", \"3000 mm\", \"Yes\".")] string value,
        [Description("Element ids; leave out to use the elements selected in Revit.")] long[]? ids = null,
        CancellationToken cancellationToken = default) =>
        _calls.Call<PlanProposal>(ToolNames.SetParameter, new SetParameterArgs(parameter, value, ids), cancellationToken);

    [McpServerTool(Name = ToolNames.CreateColumnsAtGrids, Title = "Plan columns at grids", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Plans columns of one type at grid intersections, from a base level up to a top level." + WaitsForApply)]
    public Task<PlanProposal> CreateColumnsAtGrids(
        [Description("Column type as the user named it, e.g. \"W10x33\".")] string type,
        [Description("Grid intersections as the user named them: \"C-3\", \"C-3 to C-6\", \"A-1 to C-3\" (a block), \"grid C\", or several separated by commas.")] string at,
        [Description("The level the columns stand on, e.g. \"Level 2\".")] string baseLevel,
        [Description("The level they reach; leave out for the next level up.")] string? topLevel = null,
        CancellationToken cancellationToken = default) =>
        _calls.Call<PlanProposal>(ToolNames.CreateColumnsAtGrids, new CreateColumnsArgs(type, at, baseLevel, topLevel), cancellationToken);

    [McpServerTool(Name = ToolNames.CreateWallsBetweenGrids, Title = "Plan walls between grids", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Plans straight walls of one type from grid intersection to grid intersection on a level." + WaitsForApply)]
    public Task<PlanProposal> CreateWallsBetweenGrids(
        [Description("Wall type as the user named it.")] string type,
        [Description("Wall runs: \"A-1 to A-4\" is one wall, \"A-1 to A-4 to C-4\" two; separate runs with commas.")] string between,
        [Description("The level the walls stand on.")] string level,
        [Description("Height with its unit (\"3000 mm\", \"10'\"); leave out to go up to the next level.")] string? height = null,
        CancellationToken cancellationToken = default) =>
        _calls.Call<PlanProposal>(ToolNames.CreateWallsBetweenGrids, new CreateWallsArgs(type, between, level, height), cancellationToken);

    [McpServerTool(Name = ToolNames.CreateLevel, Title = "Plan a level", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Plans a new level with a name at an elevation." + WaitsForApply)]
    public Task<PlanProposal> CreateLevel(
        [Description("The new level's name; no other level may have it.")] string name,
        [Description("Elevation with its unit (\"12000 mm\", \"40'\"); a bare number is in the project's unit.")] string elevation,
        CancellationToken cancellationToken = default) =>
        _calls.Call<PlanProposal>(ToolNames.CreateLevel, new CreateLevelArgs(name, elevation), cancellationToken);

    [McpServerTool(Name = ToolNames.GetPlanStatus, Title = "Plan status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Whether a plan is still waiting for Apply, or was applied (with the new elements' ids), cancelled, failed or replaced.")]
    public Task<PlanState> GetPlanStatus(
        [Description("The plan's id from the change tool's result, e.g. \"p3\".")] string planId,
        CancellationToken cancellationToken = default) =>
        _calls.Call<PlanState>(ToolNames.GetPlanStatus, new PlanIdArgs(planId), cancellationToken);
}
