using System.Windows;
using Autodesk.Revit.UI;

namespace RevitBimAiAgent.Services;

/// <summary>Registers the BIM AI Agent's dockable pane with Revit (done once, in OnStartup).</summary>
public sealed class AgentPaneProvider : IDockablePaneProvider
{
    public static readonly DockablePaneId PaneId = new(new Guid("4b1e7c2d-8a3f-4e65-9d07-c2f5a81b6e94"));

    private readonly FrameworkElement _content;

    public AgentPaneProvider(FrameworkElement content)
    {
        _content = content;
    }

    public void SetupDockablePane(DockablePaneProviderData data)
    {
        data.FrameworkElement = _content;
        data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
        // Hidden until the user clicks Agent Pane; after that Revit remembers whether it was open.
        data.VisibleByDefault = false;
    }
}
