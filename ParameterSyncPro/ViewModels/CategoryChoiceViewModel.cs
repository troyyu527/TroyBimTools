using CommunityToolkit.Mvvm.ComponentModel;
using ParameterSyncPro.Models;

namespace ParameterSyncPro.ViewModels;

/// <summary>A row of the category picker: the category, its count, and whether it is chosen.</summary>
public partial class CategoryChoiceViewModel : ObservableObject
{
    public CategoryChoiceViewModel(CategoryInfo info)
    {
        Info = info;
    }

    public CategoryInfo Info { get; }

    public string Label => $"{Info.Name} ({Info.ElementCount})";

    [ObservableProperty]
    private bool _isChecked;

    /// <summary>How many of its parameters are ticked (shown next to the name once its parameters are loaded).</summary>
    [ObservableProperty]
    private int _chosenParameters;
}
