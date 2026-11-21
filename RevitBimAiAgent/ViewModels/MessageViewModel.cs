using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.ViewModels;

/// <summary>
/// One message of the chat: who wrote it ("You", "Agent", "Notice") and the text, which grows while the agent writes.
/// A code answer carries its citations as chips; clicking one shows the cited chunk and its source PDF and page.
/// </summary>
public partial class MessageViewModel(string author, string text, bool isQuestion = false) : ObservableObject
{
    [ObservableProperty]
    private string _text = text;

    [ObservableProperty]
    private bool _isQuestion = isQuestion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasShownCitation), nameof(ShownSource))]
    private Citation? _shownCitation;

    public string Author { get; } = author;

    public ObservableCollection<Citation> Citations { get; } = [];

    public bool HasCitations => Citations.Count > 0;

    public bool HasShownCitation => ShownCitation is not null;

    /// <summary>"Source: 2022BC_Chapter10_MeansOfEgress.pdf, p. 33 (2022 NYC Building Code)".</summary>
    public string ShownSource => ShownCitation is { } c ? $"Source: {c.Source}, {c.Pages} ({c.Code})" : "";

    public void SetCitations(IEnumerable<Citation>? citations)
    {
        Citations.Clear();
        foreach (Citation citation in citations ?? [])
        {
            Citations.Add(citation);
        }

        ShownCitation = null;
        OnPropertyChanged(nameof(HasCitations));
    }

    /// <summary>A chip: shows that citation's text, or hides it when it is already shown.</summary>
    [RelayCommand]
    private void ShowCitation(Citation? citation) => ShownCitation = citation == ShownCitation ? null : citation;

    public override string ToString() => $"{Author}: {Text}";
}
