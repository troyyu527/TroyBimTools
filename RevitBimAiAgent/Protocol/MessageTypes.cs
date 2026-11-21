namespace RevitBimAiAgent.Protocol;

/// <summary>The kinds of <see cref="PipeMessage"/>, the pipe's names for its tools, and the hello details.</summary>
public static class MessageTypes
{
    /// <summary>Host → add-in first, then the add-in's answer; Body is a <see cref="Hello"/>.</summary>
    public const string Hello = "hello";

    /// <summary>Host → add-in: run a Revit tool (Name), Body = its arguments.</summary>
    public const string ToolCall = "tool_call";

    /// <summary>Add-in → host: the tool's result (Body) or Error.</summary>
    public const string ToolResult = "tool_result";

    /// <summary>Add-in → host (the pane's host only): Body = a <see cref="ChatTurn"/>.</summary>
    public const string Chat = "chat";

    /// <summary>Host → add-in, while it answers a chat (same Id): Body = an <see cref="AgentEvent"/>.</summary>
    public const string ChatEvent = "chat_event";

    /// <summary>Host → add-in: the turn is over (same Id); Body = the final <see cref="AgentEvent"/> (answer or question), or Error.</summary>
    public const string ChatReply = "chat_reply";

    /// <summary>Add-in → host: the user clicked Stop; Id = the chat's.</summary>
    public const string ChatCancel = "chat_cancel";

    /// <summary>Add-in → host: list the installed models (Body empty) or switch to one (Body = its name); answered by <see cref="ModelsReply"/>.</summary>
    public const string Models = "models";

    /// <summary>Host → add-in (same Id): Body = a <see cref="ModelList"/>, or Error.</summary>
    public const string ModelsReply = "models_reply";
}

/// <summary>The roles a host connects in: the pane's own host, or one started by an outside MCP client.</summary>
public static class HostRoles
{
    public const string Pane = "pane";
    public const string Mcp = "mcp";
}

/// <summary>
/// The Revit tools the add-in runs for the host (the MCP tools have the same names). Arguments and results are
/// the records in ReadTools.cs. A tool's error meant for the user is an <see cref="InvalidOperationException"/>.
/// </summary>
public static class ToolNames
{
    public const string GetRevitContext = "get_revit_context";
    public const string FindElements = "find_elements";
    public const string GetParameters = "get_parameters";
    public const string ListLevels = "list_levels";
    public const string ListGrids = "list_grids";
    public const string ListTypes = "list_types";
    public const string ListViews = "list_views";
    public const string GetSelection = "get_selection";
    public const string SelectElements = "select_elements";
    public const string ZoomTo = "zoom_to";
    public const string IsolateTemporary = "isolate_temporary";
    public const string ResetIsolation = "reset_isolation";

    // Change tools: they return a ChangePlan shown in the pane; the model changes only on Apply
    public const string SetParameter = "set_parameter";
    public const string CreateColumnsAtGrids = "create_columns_at_grids";
    public const string CreateWallsBetweenGrids = "create_walls_between_grids";
    public const string CreateLevel = "create_level";
    public const string GetPlanStatus = "get_plan_status";

    /// <summary>Host only (never sent to Revit): the local building-code index.</summary>
    public const string SearchCode = "search_code";

    /// <summary>Host: stairs in a scope against the code's riser, tread and width limits (facts from Revit).</summary>
    public const string CheckStairs = "check_stairs";

    /// <summary>Host: doors in a scope against the code's minimum clear width.</summary>
    public const string CheckDoors = "check_doors";

    /// <summary>Host: selects the elements that failed the last check.</summary>
    public const string SelectFailing = "select_failing";

    /// <summary>Revit: the Model Health Checker's engine with its default rules.</summary>
    public const string RunHealthCheck = "run_health_check";

    /// <summary>Revit: isolates the elements with issues from the last health check.</summary>
    public const string IsolateIssues = "isolate_issues";

    /// <summary>Host: wheelchair turning space in rooms (Step 7), computed from Revit's room outlines; results drawn in the view.</summary>
    public const string CheckTurningSpace = "check_turning_space";

    /// <summary>Host: clear floor space on the pull side of doors (Step 7); results drawn in the view.</summary>
    public const string CheckDoorClearance = "check_door_clearance";

    /// <summary>Revit: removes the drawn check results.</summary>
    public const string ClearCheckResults = "clear_check_results";

    /// <summary>Pipe only: the counts behind the revit://model/summary resource.</summary>
    public const string GetModelSummary = "get_model_summary";
}

/// <summary>The hello both sides send: protocol version, and the host's role.</summary>
public sealed record Hello(int Protocol, string Role);
