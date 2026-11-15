using System.Windows;
using Autodesk.Revit.UI;

namespace SmartAutoDimensioner.Services;

/// <summary>Registers the Smart Auto-Dimensioner's dockable pane with Revit (done once, in OnStartup).</summary>
public sealed class DimensionPaneProvider : IDockablePaneProvider
{
    public static readonly DockablePaneId PaneId = new(new Guid("c84e2b17-9f3a-4d6c-b5e1-73a0d9f2e48b"));

    private readonly FrameworkElement _content;

    public DimensionPaneProvider(FrameworkElement content)
    {
        _content = content;
    }

    public void SetupDockablePane(DockablePaneProviderData data)
    {
        data.FrameworkElement = _content;
        data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
        // Hidden until the user clicks Dimension Pane; after that Revit remembers whether it was open.
        data.VisibleByDefault = false;
    }
}
