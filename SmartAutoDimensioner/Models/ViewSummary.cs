namespace SmartAutoDimensioner.Models;

/// <summary>What the pane shows about the active view: its name, kind and scale, and the targets visible in it.</summary>
public sealed record ViewSummary(string ViewName, string ViewType, int Scale, int Grids, int Columns, int Doors, int Windows, int Walls = 0, int Framing = 0)
{
    /// <summary>No model is open.</summary>
    public static readonly ViewSummary NoModel = new("", "", 0, 0, 0, 0, 0);

    /// <summary>The view kinds the tool dimensions (F1): floor, ceiling and structural (engineering) plans.</summary>
    public static bool IsPlanType(string viewType) => viewType is "FloorPlan" or "CeilingPlan" or "EngineeringPlan";

    public bool IsPlan => IsPlanType(ViewType);

    /// <summary>One line for the pane: the view, or why it can't be dimensioned.</summary>
    public string Message => ViewType switch
    {
        "" => "Open a model.",
        _ when IsPlan => $"{ViewName} ({Kind}, 1:{Scale})",
        _ => $"{ViewName} is not a plan. Open a floor, ceiling or structural plan.",
    };

    private string Kind => ViewType switch
    {
        "FloorPlan" => "floor plan",
        "CeilingPlan" => "ceiling plan",
        _ => "structural plan",
    };
}
