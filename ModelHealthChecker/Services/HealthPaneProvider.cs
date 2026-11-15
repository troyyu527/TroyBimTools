using System.Windows;
using Autodesk.Revit.UI;

namespace ModelHealthChecker.Services;

/// <summary>Registers the Health Checker's dockable pane with Revit (done once, in OnStartup).</summary>
public sealed class HealthPaneProvider : IDockablePaneProvider
{
    public static readonly DockablePaneId PaneId = new(new Guid("6a2f8e0c-3b0d-4b1e-9a57-2f6a3d5c8e14"));

    private readonly FrameworkElement _content;

    public HealthPaneProvider(FrameworkElement content)
    {
        _content = content;
    }

    public void SetupDockablePane(DockablePaneProviderData data)
    {
        data.FrameworkElement = _content;
        data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
        // Hidden until the user clicks Health Pane; after that Revit remembers whether it was open.
        data.VisibleByDefault = false;
    }
}
