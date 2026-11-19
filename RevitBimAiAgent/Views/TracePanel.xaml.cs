using System.Collections.Specialized;
using System.Windows.Controls;
using RevitBimAiAgent.ViewModels;

namespace RevitBimAiAgent.Views;

/// <summary>The trace panel; shares the pane's DataContext and follows new steps to the bottom.</summary>
public partial class TracePanel : UserControl
{
    public TracePanel()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AgentPaneViewModel vm)
            {
                vm.Trace.CollectionChanged += (_, args) =>
                {
                    if (args.Action == NotifyCollectionChangedAction.Add)
                    {
                        Scroll.ScrollToEnd();
                    }
                };
            }
        };
    }
}
