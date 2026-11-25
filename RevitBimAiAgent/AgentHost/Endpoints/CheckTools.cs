using System.ComponentModel;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Models;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>The elements that failed each kind of check ("stairs", "doors", "rooms"), and which ran last; for select_failing.</summary>
public sealed class CheckMemory
{
    private readonly object _gate = new();
    private readonly Dictionary<string, IReadOnlyList<long>> _failing = new(StringComparer.OrdinalIgnoreCase);
    private string _last = "";

    public (string Check, IReadOnlyList<long> Ids) Last => Of(null);

    /// <summary>The last check of a kind named like <paramref name="check"/> ("stairs", "the doors"), or the last check of all.</summary>
    public (string Check, IReadOnlyList<long> Ids) Of(string? check)
    {
        lock (_gate)
        {
            string? key = string.IsNullOrWhiteSpace(check) ? _last
                : _failing.Keys.FirstOrDefault(k => check.Contains(k.TrimEnd('s'), StringComparison.OrdinalIgnoreCase)) ?? _last;
            return key.Length > 0 && _failing.TryGetValue(key, out IReadOnlyList<long>? ids) ? (key, ids) : ("", []);
        }
    }

    public void Remember(string check, IReadOnlyList<long> failing)
    {
        lock (_gate)
        {
            _failing[check] = failing;
            _last = check;
        }
    }
}

/// <summary>
/// Our MCP server's code checks (Step 6): Revit reads the facts, code here decides pass or fail against
/// <see cref="CodeRules"/> with each limit's citation; the model only explains. The health check runs in Revit.
/// </summary>
[McpServerToolType]
public sealed class CheckTools(IRevitBridge revit, CheckMemory memory)
{
    private const string ScopeHelp = "\"view\" (the active view, default), \"selection\", or \"model\".";

    private readonly RevitCalls _calls = new(revit);

    [McpServerTool(Name = ToolNames.CheckStairs, Title = "Check stairs against the code", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Checks the stairs in a scope against the 2022 NYC Building Code: riser height 4–7 in (§1011.5.2), tread depth 11 in min " +
        "(§1011.5.2), width 44 in min (§1011.2). Returns pass or fail per stair with values, limits and citations, and a summary.")]
    public async Task<CheckReport> CheckStairs([Description("Where: " + ScopeHelp)] string? scope = null, CancellationToken cancellationToken = default)
    {
        FactsPage<StairFact> facts = await _calls.Call<FactsPage<StairFact>>(PipeCalls.GetStairFacts, new ScopeArgs(scope), cancellationToken).ConfigureAwait(false);
        CheckReport report = CodeChecks.Stairs(facts.Scope, facts.Items);
        memory.Remember(report.Check, report.FailingIds);
        return report;
    }

    [McpServerTool(Name = ToolNames.CheckDoors, Title = "Check door widths against the code", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Checks the doors in a scope against the 2022 NYC Building Code's minimum clear width of 32 in (§1010.1.1.1), using each " +
        "door type's nominal width. Returns pass or fail per door with values, limits and citations, and a summary.")]
    public async Task<CheckReport> CheckDoors([Description("Where: " + ScopeHelp)] string? scope = null, CancellationToken cancellationToken = default)
    {
        FactsPage<DoorFact> facts = await _calls.Call<FactsPage<DoorFact>>(PipeCalls.GetDoorFacts, new ScopeArgs(scope), cancellationToken).ConfigureAwait(false);
        CheckReport report = CodeChecks.Doors(facts.Scope, facts.Items);
        memory.Remember(report.Check, report.FailingIds);
        return report;
    }

    [McpServerTool(Name = ToolNames.CheckTurningSpace, Title = "Check wheelchair turning space", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Checks whether rooms have a 60 in (1525 mm) wheelchair turning circle (ICC A117.1 §304.3.1, required by NYC BC §1101.2), " +
        "computed from the room outlines and the fixtures, casework and furniture in them. By default the rooms named like toilets, " +
        "restrooms or baths. Returns pass or fail per room with the largest circle that fits, and draws the circles in the view.")]
    public async Task<CheckReport> CheckTurningSpace(
        [Description("Where: " + ScopeHelp)] string? scope = null,
        [Description("Only rooms on this level, as the user named it.")] string? level = null,
        [Description("Words in the room names to check, separated by \"|\" (default: toilet|restroom|washroom|bath|wc|lavatory|accessible).")] string? rooms = null,
        CancellationToken cancellationToken = default)
    {
        FactsPage<RoomGeometry> facts = await _calls.Call<FactsPage<RoomGeometry>>(PipeCalls.GetRoomGeometry, new RoomScopeArgs(scope, level, rooms), cancellationToken).ConfigureAwait(false);
        List<TurningSpaceResult> results = facts.Items.Select(r => TurningSpaceCheck.Check(r, CodeRules.TurningSpace.LimitMm)).ToList();
        CheckReport report = CodeChecks.TurningSpace(facts.Scope, results);
        memory.Remember(report.Check, report.FailingIds);
        var shapes = new List<CheckShape>();
        foreach ((RoomGeometry room, TurningSpaceResult result) in facts.Items.Zip(results))
        {
            if (result.Center is { } center)
            {
                shapes.Add(new CheckShape(Plan.Circle(center, result.LargestDiameterMm / 2), room.ElevationMm, result.Pass));
            }

            if (!result.Pass && room.Loops.Count > 0)
            {
                shapes.Add(new CheckShape(room.Loops[0], room.ElevationMm, false));
            }
        }

        await Draw(shapes, cancellationToken).ConfigureAwait(false);
        return report;
    }

    [McpServerTool(Name = ToolNames.CheckDoorClearance, Title = "Check door clearances", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Checks the clear floor space on the pull side of doors: 60 in (1525 mm) deep and 18 in (455 mm) beyond the latch (ICC A117.1 " +
        "§404.2.4.1, front approach; required by NYC BC §1101.2), against the room's walls and fixtures. Returns pass or fail per door " +
        "and draws each rectangle in the view.")]
    public async Task<CheckReport> CheckDoorClearance([Description("Where: " + ScopeHelp)] string? scope = null, CancellationToken cancellationToken = default)
    {
        DoorGeometryPage facts = await _calls.Call<DoorGeometryPage>(PipeCalls.GetDoorGeometry, new ScopeArgs(scope), cancellationToken).ConfigureAwait(false);
        List<DoorClearanceResult> results = facts.Doors.Select(d => DoorClearanceCheck.Check(d, facts.Rooms)).ToList();
        CheckReport report = CodeChecks.DoorClearance(facts.Scope, results);
        memory.Remember(report.Check, report.FailingIds);
        await Draw(facts.Doors.Zip(results).Select(p => new CheckShape(p.Second.Rectangle, p.First.ElevationMm, p.Second.Pass)).ToList(), cancellationToken).ConfigureAwait(false);
        return report;
    }

    [McpServerTool(Name = ToolNames.ClearCheckResults, Title = "Clear the drawn check results", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Removes the circles and rectangles the turning-space and door-clearance checks drew in the view.")]
    public Task<CheckShapesResult> ClearCheckResults(CancellationToken cancellationToken = default) => Draw([], cancellationToken);

    private Task<CheckShapesResult> Draw(IReadOnlyList<CheckShape> shapes, CancellationToken cancellationToken) =>
        _calls.Call<CheckShapesResult>(PipeCalls.ShowCheckShapes, new CheckShapesArgs(shapes), cancellationToken);

    [McpServerTool(Name = ToolNames.SelectFailing, Title = "Select what failed", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Selects in Revit the elements that failed a check (stairs, doors, rooms; by default the last one). Changes the selection only, never the model.")]
    public async Task<ViewActionResult> SelectFailing(
        [Description("Which check's failures: \"stairs\", \"doors\" or \"rooms\"; leave out for the last check.")] string? check = null,
        [Description("Same as check (models often call it scope).")] string? scope = null,
        CancellationToken cancellationToken = default)
    {
        (string last, IReadOnlyList<long> ids) = memory.Of(check ?? scope);
        if (last.Length == 0)
        {
            throw new McpException("No check has run yet in this session; run one first (e.g. check_stairs).");
        }

        if (ids.Count == 0)
        {
            return new ViewActionResult("", 0, [], $"Nothing failed the last check ({last}); nothing to select.");
        }

        return await _calls.Call<ViewActionResult>(ToolNames.SelectElements, new ElementIdsArgs([.. ids]), cancellationToken).ConfigureAwait(false);
    }

    [McpServerTool(Name = ToolNames.RunHealthCheck, Title = "Run the Model Health Checker", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Runs the Model Health Checker (its default rules: required parameters, naming, duplicate Marks, Revit warnings) " +
        "in a scope; returns the score (0–100), issue counts by severity and the rules with most issues.")]
    public Task<HealthSummary> RunHealthCheck([Description("Where: " + ScopeHelp)] string? scope = null, CancellationToken cancellationToken = default) =>
        _calls.Call<HealthSummary>(ToolNames.RunHealthCheck, new ScopeArgs(scope), cancellationToken);

    [McpServerTool(Name = ToolNames.IsolateIssues, Title = "Isolate the health issues", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Temporarily isolates, in the active view, the elements with issues from the last health check (reset_isolation shows all again).")]
    public Task<IsolateIssuesResult> IsolateIssues(CancellationToken cancellationToken = default) =>
        _calls.Call<IsolateIssuesResult>(ToolNames.IsolateIssues, null, cancellationToken);
}

/// <summary>Our MCP server's prompt for a code review of the active view.</summary>
[McpServerPromptType]
public sealed class CheckPrompts
{
    [McpServerPrompt(Name = "qa_this_view", Title = "QA this view")]
    [Description("Checks the stairs and doors in the active view against the NYC code and runs the model health check there; a short report.")]
    public static ChatMessage QaThisView() =>
        new(ChatRole.User,
            $"Review the active Revit view: call {ToolNames.CheckStairs} and {ToolNames.CheckDoors} with scope \"view\", then " +
            $"{ToolNames.RunHealthCheck} with scope \"view\". Report what failed with values, limits and citations exactly as the tools " +
            "give them (they decide pass or fail), then the health score and the rules with most issues. Keep it short.");
}
