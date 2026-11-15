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
    /// dimensions in the view unless elements were picked (F8). Clears the preview.
    /// </summary>
    Task<RunReport> RunAsync(RunRequest request);

    /// <summary>Draws the planned strings in the active view without creating anything (F10); returns how many.</summary>
    Task<int> PreviewAsync(RunRequest request);

    /// <summary>Removes the preview drawing.</summary>
    Task ClearPreviewAsync();

    /// <summary>Lets the user pick grids, walls, columns, doors and windows (F11); empty when cancelled.</summary>
    Task<IReadOnlyList<long>> PickAsync();

    /// <summary>Deletes the tool's dimensions in the active view (F8); returns how many.</summary>
    Task<int> RemoveToolDimensionsAsync();
}
