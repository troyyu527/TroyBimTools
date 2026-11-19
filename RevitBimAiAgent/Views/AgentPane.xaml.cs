using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Controls;
using RevitBimAiAgent.ViewModels;

namespace RevitBimAiAgent.Views;

/// <summary>The agent pane's view; its DataContext is an AgentPaneViewModel. Keeps the newest message in sight.</summary>
public partial class AgentPane : Page
{
    public AgentPane()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AgentPaneViewModel vm)
            {
                vm.Messages.CollectionChanged += (_, args) =>
                {
                    if (args.Action == NotifyCollectionChangedAction.Add && args.NewItems?[0] is MessageViewModel message)
                    {
                        ChatScroll.ScrollToEnd();
                        // A streamed answer grows: keep its end in sight
                        message.PropertyChanged += FollowText;
                    }
                };
            }
        };
    }

    private void FollowText(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MessageViewModel.Text) && ChatScroll.VerticalOffset >= ChatScroll.ScrollableHeight - 40)
        {
            ChatScroll.ScrollToEnd();
        }
    }
}
