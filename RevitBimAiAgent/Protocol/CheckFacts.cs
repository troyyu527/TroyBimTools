namespace RevitBimAiAgent.Protocol;

// Code checks (Step 6): Revit reads the facts (lengths in millimetres); the host decides pass or fail against
// CodeRules, never the model. The Health Checker's engine runs in Revit.

/// <summary>Calls the host makes to the add-in that no MCP client sees directly.</summary>
public static class PipeCalls
{
    public const string GetStairFacts = "get_stair_facts";
    public const string GetDoorFacts = "get_door_facts";

    /// <summary>Step 7: rooms in plan with their obstacles (<see cref="RoomScopeArgs"/>).</summary>
    public const string GetRoomGeometry = "get_room_geometry";

    /// <summary>Step 7: doors in plan with the rooms on both sides (<see cref="ScopeArgs"/>).</summary>
    public const string GetDoorGeometry = "get_door_geometry";

    /// <summary>Step 7: draws check results in the view (<see cref="CheckShapesArgs"/>), replacing earlier ones.</summary>
    public const string ShowCheckShapes = "show_check_shapes";
}

/// <param name="Scope">"view" (the active view, default), "selection", or "model".</param>
public sealed record ScopeArgs(string? Scope = null)
{
    public const string View = "view";
    public const string Selection = "selection";
    public const string Model = "model";

    /// <summary>The scope named, or the active view; an unknown name is an error that lists the three.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Resolved => (Scope ?? View).Trim().ToLowerInvariant() switch
    {
        "" or "view" or "active view" or "this view" => View,
        "selection" or "selected" => Selection,
        "model" or "whole model" or "all" => Model,
        _ => throw new InvalidOperationException($"Unknown scope \"{Scope}\". Use \"view\", \"selection\" or \"model\"."),
    };
}

/// <summary>Facts read in one scope.</summary>
/// <param name="Scope">"view: L2", "selection (3)", "model".</param>
public sealed record FactsPage<T>(string Scope, IReadOnlyList<T> Items);

/// <summary>A stair as built: Revit's actual riser height and tread depth, and the narrowest run's width.</summary>
public sealed record StairFact(long Id, string Name, string? Mark, string? BaseLevel, string? TopLevel, int Risers, double RiserMm, double TreadMm, double? WidthMm);

/// <summary>A door; its width is the type's nominal leaf width (the clear opening is smaller).</summary>
public sealed record DoorFact(long Id, string Name, string? Mark, string? Level, double? WidthMm);

/// <summary>What run_health_check returns: the Health Checker's score and counts, and the rules with most issues.</summary>
public sealed record HealthSummary(string Scope, string RuleSet, int Checked, double Score, int Critical, int Warning, int Info,
    IReadOnlyList<HealthRuleCount> TopRules, int ElementsWithIssues, IReadOnlyList<string> Problems, long Ms);

public sealed record HealthRuleCount(string Rule, string Severity, int Issues, string Example);

/// <summary>What isolate_issues did.</summary>
public sealed record IsolateIssuesResult(string View, int Isolated, string Note);
