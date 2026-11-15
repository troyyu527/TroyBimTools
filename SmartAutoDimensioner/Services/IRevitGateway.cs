using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>What the pane asks of Revit. The Revit implementation runs each call through the ExternalEvent.</summary>
public interface IRevitGateway
{
    /// <summary>The active view: its kind and scale and the targets visible in it.</summary>
    Task<ViewSummary> ReadActiveViewAsync();

    /// <summary>Plans and creates the strings for the ticked targets in the active plan view, as one undo (F7).</summary>
    Task<RunReport> RunAsync(DimensionTargets targets, double offsetPaperMm);
}
