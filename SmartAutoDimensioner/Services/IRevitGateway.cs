using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>What the pane asks of Revit. The Revit implementation runs each call through the ExternalEvent.</summary>
public interface IRevitGateway
{
    /// <summary>The active view: its kind and scale and the targets visible in it.</summary>
    Task<ViewSummary> ReadActiveViewAsync();

    /// <summary>The project's linear dimension types (F6).</summary>
    Task<IReadOnlyList<DimensionTypeChoice>> ReadDimensionTypesAsync();

    /// <summary>
    /// Plans and creates the strings in the active plan view as one undo (F7); replaces the tool's earlier
    /// dimensions in the view unless elements were picked (F8).
    /// </summary>
    Task<RunReport> RunAsync(RunRequest request);

    /// <summary>
    /// Lets the user pick elements of the ticked targets (F11) with Revit's Finish / Cancel, starting from the
    /// current picks (a click on a selected one deselects it). Cancel returns the current picks unchanged.
    /// </summary>
    Task<IReadOnlyList<long>> PickAsync(IReadOnlyList<long> current, DimensionTargets targets);

    /// <summary>Live offset: moves the tool's dimensions in the active view to the request's offset; returns how many moved.</summary>
    Task<int> MoveToolDimensionsAsync(RunRequest request);

    /// <summary>The pane settings saved in the active project by its last Run (null when none), and which project it is.</summary>
    Task<SavedSettings> ReadProjectSettingsAsync();

    /// <summary>Deletes the tool's dimensions in the active view (F8); returns how many.</summary>
    Task<int> RemoveToolDimensionsAsync();
}
