using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>
/// Which tools each intent may use, and the shortlist the agent loop is offered: small models choose far better
/// from a handful of tools than from all of them. Pure.
/// </summary>
public static class ToolCatalog
{
    /// <summary>The loop never offers more tools than this.</summary>
    public const int MaxShortlist = 6;

    private static readonly string[] ReadTools =
    [
        ToolNames.FindElements, ToolNames.GetParameters, ToolNames.ListLevels, ToolNames.ListGrids,
        ToolNames.ListTypes, ToolNames.ListViews, ToolNames.GetSelection, ToolNames.GetRevitContext,
    ];

    // Most useful first: the shortlist tops up the router's picks from the front of these lists.
    // list_types is in the view shortlist so "the doors of type 36" x 84"" can be matched to types (Step 3 probe).
    private static readonly string[] ViewTools =
    [
        ToolNames.FindElements, ToolNames.SelectElements, ToolNames.IsolateTemporary, ToolNames.ResetIsolation,
        ToolNames.ZoomTo, ToolNames.ListTypes, ToolNames.GetSelection, ToolNames.ListLevels, ToolNames.SelectFailing, ToolNames.IsolateIssues,
        ToolNames.ClearCheckResults,
    ];

    // Change tools make a plan the user applies in the pane; the read tools help find what to change
    private static readonly string[] ChangeTools =
    [
        ToolNames.SetParameter, ToolNames.CreateColumnsAtGrids, ToolNames.CreateWallsBetweenGrids, ToolNames.CreateLevel,
        ToolNames.GetSelection, ToolNames.FindElements, ToolNames.ListTypes, ToolNames.ListGrids, ToolNames.ListLevels, ToolNames.GetPlanStatus,
    ];

    // Code questions search the local code index only
    private static readonly string[] CodeTools = [ToolNames.SearchCode];

    // Code checks: code decides pass or fail; search_code for the rare question about a limit
    private static readonly string[] CheckTools =
    [
        ToolNames.CheckStairs, ToolNames.CheckDoors, ToolNames.CheckTurningSpace, ToolNames.CheckDoorClearance, ToolNames.SelectFailing,
        ToolNames.SearchCode, ToolNames.ClearCheckResults,
    ];

    private static readonly string[] HealthTools = [ToolNames.RunHealthCheck, ToolNames.IsolateIssues, ToolNames.ResetIsolation, ToolNames.SelectElements];

    /// <summary>One line per tool, for the router's prompt.</summary>
    public static readonly IReadOnlyDictionary<string, string> Summaries = new Dictionary<string, string>
    {
        [ToolNames.GetRevitContext] = "the open model, active view and selection count",
        [ToolNames.FindElements] = "elements of a category, optionally on a level and with a parameter condition",
        [ToolNames.GetParameters] = "parameter values of elements by id",
        [ToolNames.ListLevels] = "levels and elevations",
        [ToolNames.ListGrids] = "grid lines",
        [ToolNames.ListTypes] = "family types of a category and how many use each",
        [ToolNames.ListViews] = "views",
        [ToolNames.GetSelection] = "the selected elements",
        [ToolNames.SelectElements] = "select elements by id",
        [ToolNames.ZoomTo] = "zoom the view to elements",
        [ToolNames.IsolateTemporary] = "temporarily isolate elements in the view",
        [ToolNames.ResetIsolation] = "show everything again",
        [ToolNames.SetParameter] = "plan a parameter value change on elements or the selection (applied in the pane)",
        [ToolNames.CreateColumnsAtGrids] = "plan columns at grid intersections (applied in the pane)",
        [ToolNames.CreateWallsBetweenGrids] = "plan walls between grid intersections (applied in the pane)",
        [ToolNames.CreateLevel] = "plan a new level at an elevation (applied in the pane)",
        [ToolNames.GetPlanStatus] = "whether a plan was applied or cancelled",
        [ToolNames.CheckStairs] = "check stairs (riser, tread, width) in the view, selection or model against the NYC code; pass/fail with citations",
        [ToolNames.CheckDoors] = "check door widths in the view, selection or model against the NYC code; pass/fail with citations",
        [ToolNames.CheckTurningSpace] = "check wheelchair turning space (60 in circle) in toilet rooms or other rooms; draws the circles",
        [ToolNames.CheckDoorClearance] = "check the clear floor space on the pull side of doors; draws the rectangles",
        [ToolNames.ClearCheckResults] = "remove the circles and rectangles the checks drew",
        [ToolNames.SelectFailing] = "select the elements that failed the last check",
        [ToolNames.RunHealthCheck] = "run the Model Health Checker: score, issue counts, rules with most issues",
        [ToolNames.IsolateIssues] = "isolate the elements with issues from the last health check",
        [ToolNames.SearchCode] = "search the local index of NYC building codes for what they require (with section and page)",
    };

    /// <summary>The tools <paramref name="intent"/> may use; empty when it needs none (or none exist yet).</summary>
    public static IReadOnlyList<string> Allowed(Intent intent) => intent switch
    {
        Intent.Read => ReadTools,
        Intent.ViewAction => ViewTools,
        Intent.Change => ChangeTools,
        Intent.CodeQuestion => CodeTools,
        Intent.CodeCheck => CheckTools,
        Intent.HealthCheck => HealthTools,
        _ => [],
    };

    /// <summary>
    /// The tools offered to the loop: the router's picks that the intent allows, topped up from the intent's own
    /// list (its most useful tools first) to at most <see cref="MaxShortlist"/>. When the user's words name the
    /// selection (<paramref name="scopeHint"/> "selection", see <see cref="ScopeHint"/>), get_selection is always
    /// offered if the intent allows it: without it the model can't learn the selected ids (in Revit, "the Comments
    /// of the selected door" routed to six read tools without it, and the model gave no answer).
    /// </summary>
    public static string[] Shortlist(RouterDecision decision, string? scopeHint = null)
    {
        IReadOnlyList<string> allowed = Allowed(decision.Intent);
        List<string> tools = decision.Tools
            .Where(allowed.Contains)
            .Concat(allowed)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxShortlist)
            .ToList();
        if (scopeHint == "selection" && allowed.Contains(ToolNames.GetSelection) && !tools.Contains(ToolNames.GetSelection))
        {
            if (tools.Count == MaxShortlist)
            {
                tools.RemoveAt(tools.Count - 1);
            }

            tools.Add(ToolNames.GetSelection);
        }

        return [.. tools];
    }

    /// <summary>
    /// A fixed answer for intents the agent can't serve yet (or ever), so no model call is spent on them; null when
    /// the loop answers.
    /// </summary>
    public static string? FixedAnswer(Intent intent) => intent switch
    {
        Intent.OutOfScope => "I can only help with the Revit model that is open and with the indexed New York City building codes.",
        _ => null,
    };
}
