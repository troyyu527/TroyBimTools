namespace RevitBimAiAgent.Protocol;

// Arguments and results of the read tools and view actions (see ToolNames). Lengths are in millimetres;
// a value as Revit shows it (project units) is text.

/// <param name="Category">A model category, e.g. "Walls", "door", "OST_Rooms".</param>
/// <param name="Level">Only elements on this level (by name).</param>
/// <param name="Parameter">Only elements whose parameter matches: its name ("Mark", "Fire Rating"), a built-in name or a shared-parameter GUID.</param>
/// <param name="Op">One of <see cref="ConditionOps.All"/>; default "equals" with a value, "has_value" without.</param>
/// <param name="Value">The value to compare with, in project units ("20" = 20 ft in a feet model) or with units ("6 m").</param>
/// <param name="Type">Only elements of this type (<see cref="Naming.MatchType"/>: its exact name, or a part only one type contains).</param>
public sealed record FindElementsArgs(string Category, string? Level = null, string? Parameter = null, string? Op = null, string? Value = null, string? Type = null);

/// <param name="Ids">Element ids (at most 50).</param>
/// <param name="Names">Parameter names to read; none = every instance parameter with a value.</param>
public sealed record GetParametersArgs(long[] Ids, string[]? Names = null);

public sealed record CategoryArgs(string Category);

/// <param name="ViewType">Only this kind of view, e.g. "FloorPlan", "Section", "ThreeD", "Sheet".</param>
public sealed record ListViewsArgs(string? ViewType = null);

public sealed record ElementIdsArgs(long[] Ids);

/// <summary>One element in a list.</summary>
/// <param name="Name">The element's name (for walls and most families: the type's name; rooms: name and number).</param>
/// <param name="Parameters">The value of the parameter a search filtered on, when there was one.</param>
public sealed record ElementRow(long Id, string Category, string Name, string? Family, string? Type, string? Level,
    IReadOnlyDictionary<string, string?>? Parameters = null);

/// <param name="Parameters">Name → value as Revit shows it (null: the parameter has no value).</param>
/// <param name="NotFound">Requested names the element (and its type) doesn't have.</param>
/// <param name="Error">Set when there is no element with this id.</param>
public sealed record ElementParameters(long Id, string? Category, string? Name, IReadOnlyDictionary<string, string?> Parameters,
    IReadOnlyList<string> NotFound, string? Error = null);

/// <param name="ElevationMm">Elevation in millimetres.</param>
/// <param name="Elevation">As Revit shows it in this model's units.</param>
public sealed record LevelInfo(long Id, string Name, double ElevationMm, string Elevation);

/// <summary>A grid line; start and end are plan points (X, Y) in millimetres.</summary>
public sealed record GridInfo(long Id, string Name, bool Curved, double[] StartMm, double[] EndMm);

public sealed record TypeInfo(long Id, string Family, string Name, int Instances);

public sealed record ViewInfo(long Id, string Name, string ViewType, string? Level, bool Active);

public sealed record CategoryCount(string Category, int Count);

/// <summary>Element counts per model category (the revit://model/summary resource).</summary>
public sealed record ModelSummary(string? DocumentTitle, int Total, IReadOnlyList<CategoryCount> Categories);

/// <summary>What a view action did.</summary>
/// <param name="View">The active view it acted in.</param>
/// <param name="Count">Elements selected, zoomed to or isolated.</param>
/// <param name="Missing">Requested ids that aren't elements of the model (or aren't in the view).</param>
public sealed record ViewActionResult(string View, int Count, IReadOnlyList<long> Missing, string? Note = null);
