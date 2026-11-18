namespace RevitBimAiAgent.Protocol;

/// <summary>What is open in Revit: the document, the active view and its level, and the selection.</summary>
/// <param name="DocumentTitle">Null when no model is open.</param>
/// <param name="ViewName">The active view's name.</param>
/// <param name="ViewType">Revit's view type, e.g. "FloorPlan", "ThreeD".</param>
/// <param name="LevelName">The level the view is associated with; null for views without one (3D, sections, sheets).</param>
/// <param name="SelectionCount">Elements selected now.</param>
public sealed record RevitContext(string? DocumentTitle, string? ViewName, string? ViewType, string? LevelName, int SelectionCount);
