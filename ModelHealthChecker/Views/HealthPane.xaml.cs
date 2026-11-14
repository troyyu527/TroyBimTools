using System.Windows.Controls;

namespace ModelHealthChecker.Views;

/// <summary>The dockable pane's page; its DataContext is a HealthViewModel.</summary>
public partial class HealthPane : Page
{
    public HealthPane()
    {
        InitializeComponent();
    }
}
