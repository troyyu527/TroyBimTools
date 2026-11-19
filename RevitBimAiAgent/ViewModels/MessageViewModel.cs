using CommunityToolkit.Mvvm.ComponentModel;

namespace RevitBimAiAgent.ViewModels;

/// <summary>One message of the chat: who wrote it ("You", "Agent", "Notice") and the text, which grows while the agent writes.</summary>
public partial class MessageViewModel(string author, string text, bool isQuestion = false) : ObservableObject
{
    [ObservableProperty]
    private string _text = text;

    [ObservableProperty]
    private bool _isQuestion = isQuestion;

    public string Author { get; } = author;

    public override string ToString() => $"{Author}: {Text}";
}
