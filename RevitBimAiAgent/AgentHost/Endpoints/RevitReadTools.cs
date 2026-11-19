using System.ComponentModel;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>
/// Our MCP server's read tools: each one forwards to the add-in over the pipe and returns what Revit reports.
/// Lists hold at most 50 rows, with the total and a note when more matched.
/// </summary>
[McpServerToolType]
public sealed class RevitReadTools(IRevitBridge revit)
{
    private readonly RevitCalls _calls = new(revit);

    [McpServerTool(Name = ToolNames.GetRevitContext, Title = "Revit context", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("What is open in Revit now: the model's title, the active view's name and type, the view's level, and how many elements are selected.")]
    public Task<RevitContext> GetRevitContext(CancellationToken cancellationToken) =>
        _calls.Call<RevitContext>(ToolNames.GetRevitContext, null, cancellationToken);

    [McpServerTool(Name = ToolNames.FindElements, Title = "Find elements", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Finds elements of one category, optionally on one level, of one type and with a parameter condition. Returns id, name, family, type and level " +
        "(at most 50 rows, with the total count). Example: walls on Level 2 whose Fire Rating equals 1 HR.")]
    public Task<RowPage<ElementRow>> FindElements(
        [Description("Category, e.g. Walls, Doors, Windows, Floors, Rooms, Columns, Structural Columns, Stairs.")] string category,
        [Description("Only elements on this level: its whole name, e.g. \"Level 2\" or \"L1 - Block 43\".")] string? level = null,
        [Description("Parameter to filter on, by its name in Revit (e.g. \"Mark\", \"Fire Rating\", \"Length\").")] string? parameter = null,
        [Description("Comparison: equals, not_equals, contains, greater_than, less_than, has_value, is_empty. Default: equals with a value, has_value without.")] string? op = null,
        [Description("Value to compare with, in the model's units or with units (\"20\", \"6 m\", \"1 HR\").")] string? value = null,
        [Description("Only when the user names a type: its name, or a part of it that only one type contains.")] string? type = null,
        CancellationToken cancellationToken = default) =>
        _calls.Call<RowPage<ElementRow>>(ToolNames.FindElements, new FindElementsArgs(category, level, parameter, op, value, type), cancellationToken);

    [McpServerTool(Name = ToolNames.GetParameters, Title = "Get parameters", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Reads parameter values of elements by id (at most 50), as Revit shows them. Without names: every instance parameter that has a value. " +
        "Names not on the element are read from its type.")]
    public Task<IReadOnlyList<ElementParameters>> GetParameters(
        [Description("Element ids, from find_elements or get_selection.")] long[] ids,
        [Description("Parameter names to read, e.g. [\"Mark\", \"Fire Rating\"]; leave out for all.")] string[]? names = null,
        CancellationToken cancellationToken = default) =>
        _calls.Call<IReadOnlyList<ElementParameters>>(ToolNames.GetParameters, new GetParametersArgs(ids, names), cancellationToken);

    [McpServerTool(Name = ToolNames.ListLevels, Title = "List levels", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The model's levels from lowest to highest, with elevations (millimetres, and as shown in the model's units).")]
    public Task<RowPage<LevelInfo>> ListLevels(CancellationToken cancellationToken) =>
        _calls.Call<RowPage<LevelInfo>>(ToolNames.ListLevels, null, cancellationToken);

    [McpServerTool(Name = ToolNames.ListGrids, Title = "List grids", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The model's grid lines by name (A, B, … 1, 2, …) with start and end points in plan, in millimetres.")]
    public Task<RowPage<GridInfo>> ListGrids(CancellationToken cancellationToken) =>
        _calls.Call<RowPage<GridInfo>>(ToolNames.ListGrids, null, cancellationToken);

    [McpServerTool(Name = ToolNames.ListTypes, Title = "List types", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The family types of one category (e.g. the wall types, door types) and how many elements use each, most used first.")]
    public Task<RowPage<TypeInfo>> ListTypes(
        [Description("Category, e.g. Walls, Doors, Columns.")] string category,
        CancellationToken cancellationToken = default) =>
        _calls.Call<RowPage<TypeInfo>>(ToolNames.ListTypes, new CategoryArgs(category), cancellationToken);

    [McpServerTool(Name = ToolNames.ListViews, Title = "List views", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The model's views (not templates): name, type, level, and which one is active.")]
    public Task<RowPage<ViewInfo>> ListViews(
        [Description("Only this kind: FloorPlan, CeilingPlan, Section, Elevation, ThreeD, DrawingSheet, Schedule.")] string? viewType = null,
        CancellationToken cancellationToken = default) =>
        _calls.Call<RowPage<ViewInfo>>(ToolNames.ListViews, new ListViewsArgs(viewType), cancellationToken);

    [McpServerTool(Name = ToolNames.GetSelection, Title = "Get selection", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The elements the user has selected in Revit now.")]
    public Task<RowPage<ElementRow>> GetSelection(CancellationToken cancellationToken) =>
        _calls.Call<RowPage<ElementRow>>(ToolNames.GetSelection, null, cancellationToken);
}
