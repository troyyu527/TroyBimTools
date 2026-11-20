namespace RevitBimAiAgent.Protocol;

// Change tools never change the model (F4): they return a ChangePlan, which the pane previews and the user applies
// as one undo step, or cancels. Lengths are in millimetres; values for Revit are already in its internal units.

/// <summary>What one plan item does.</summary>
public static class PlanActions
{
    public const string SetParameter = "set_parameter";
    public const string CreateColumn = "create_column";
    public const string CreateWall = "create_wall";
    public const string CreateLevel = "create_level";
}

/// <summary>The value a parameter is set to: text, a number in Revit's internal units, or a whole number (Yes/No = 1/0).</summary>
public sealed record PlanValue(string? Text = null, double? Internal = null, int? Integer = null);

/// <summary>
/// One change. <paramref name="Label"/> is what the preview shows ("D101: Fire Rating 45 MIN → 1 HR", "C-3: W10X33, L2 → L3").
/// Set a parameter: <paramref name="ElementId"/> (the element, or the type for a type parameter), <paramref name="Parameter"/>,
/// <paramref name="Before"/> → <paramref name="After"/> as Revit shows them, <paramref name="Value"/>.
/// New column: <paramref name="TypeId"/>, <paramref name="LevelId"/> (base), <paramref name="TopLevelId"/>, <paramref name="StartMm"/> (X, Y).
/// New wall: <paramref name="TypeId"/>, <paramref name="LevelId"/>, <paramref name="StartMm"/> → <paramref name="EndMm"/>, and
/// <paramref name="TopLevelId"/> or <paramref name="HeightMm"/>. New level: <paramref name="Name"/>, <paramref name="ElevationMm"/>.
/// </summary>
public sealed record PlanItem(
    string Action,
    string Label,
    long? ElementId = null,
    string? Parameter = null,
    string? Before = null,
    string? After = null,
    PlanValue? Value = null,
    long? TypeId = null,
    long? LevelId = null,
    long? TopLevelId = null,
    double[]? StartMm = null,
    double[]? EndMm = null,
    double? HeightMm = null,
    double? ElevationMm = null,
    string? Name = null);

/// <param name="Id">Short id the tools and get_plan_status use.</param>
/// <param name="Title">The undo name ("Set Fire Rating on 3 beams", "4 columns W10X33").</param>
/// <param name="Affected">Elements the plan changes or creates (a type parameter counts every element of the type).</param>
/// <param name="Warnings">What the user should know before Apply (items left out, type parameters, reference grids skipped).</param>
public sealed record ChangePlan(string Id, string Title, IReadOnlyList<PlanItem> Items, int Affected, IReadOnlyList<string> Warnings)
{
    /// <summary>A plan changes at most this many elements (N2).</summary>
    public const int MaxElements = 200;
}

/// <summary>Where a plan is.</summary>
public static class PlanStatus
{
    /// <summary>Shown in the pane, waiting for Apply or Cancel.</summary>
    public const string Waiting = "waiting";
    public const string Applied = "applied";
    public const string Cancelled = "cancelled";

    /// <summary>Apply ran, and Revit refused part or all of it (nothing of a refused item stays).</summary>
    public const string Failed = "failed";

    /// <summary>Replaced by a newer plan before it was applied.</summary>
    public const string Replaced = "replaced";
}

/// <summary>What a change tool returns to the model or MCP client: the plan is in the pane; nothing has changed yet.</summary>
public sealed record PlanProposal(string PlanId, string Title, int Items, int Affected, IReadOnlyList<string> Preview, IReadOnlyList<string> Warnings, string Status, string Next)
{
    /// <summary>What <see cref="Next"/> says.</summary>
    public const string WaitsForApply =
        "Nothing has changed yet. The preview is in Revit's BIM AI Agent pane; the user applies it there with Apply (one undo step) or Cancel. " +
        "Tell the user what the plan does and that it waits for Apply; don't say it is done.";
}

/// <summary>What happened to a plan (get_plan_status).</summary>
/// <param name="Created">Ids of the new elements, once applied.</param>
public sealed record PlanState(string PlanId, string Status, string? Message = null, IReadOnlyList<long>? Created = null);

/// <param name="Parameter">A parameter name ("Fire Rating", "Mark", "Comments").</param>
/// <param name="Value">The new value as the user says it, with or without its unit ("1 HR", "3000 mm", "Yes").</param>
/// <param name="Ids">The elements; none = the current selection.</param>
public sealed record SetParameterArgs(string Parameter, string Value, long[]? Ids = null);

/// <param name="Type">Column type (its name, or a part only one type contains), e.g. "W10x33".</param>
/// <param name="At">Grid intersections (<see cref="GridMath"/>): "C-3", "C-3 to C-6", "A-1 to C-3", "grid C".</param>
/// <param name="BaseLevel">The level the columns stand on.</param>
/// <param name="TopLevel">The level they reach; default the next level up.</param>
public sealed record CreateColumnsArgs(string Type, string At, string BaseLevel, string? TopLevel = null);

/// <param name="Type">Wall type (its name, or a part only one type contains).</param>
/// <param name="Between">Wall runs between grid intersections, e.g. "A-1 to A-4" or "A-1 to A-4, A-4 to C-4" (one wall per run).</param>
/// <param name="Level">The level the walls stand on.</param>
/// <param name="Height">Unconnected height with a unit ("3000 mm", "10'"); default up to the next level.</param>
public sealed record CreateWallsArgs(string Type, string Between, string Level, string? Height = null);

/// <param name="Elevation">With a unit ("12000 mm", "40'"); a bare number is in the project's unit.</param>
public sealed record CreateLevelArgs(string Name, string Elevation);

public sealed record PlanIdArgs(string PlanId);
