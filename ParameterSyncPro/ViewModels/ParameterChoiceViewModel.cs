using CommunityToolkit.Mvvm.ComponentModel;
using ParameterSyncPro.Models;

namespace ParameterSyncPro.ViewModels;

/// <summary>A row of the parameter picker: name, kind and unit, read-only state, and whether it is ticked.</summary>
public partial class ParameterChoiceViewModel : ObservableObject
{
    public ParameterChoiceViewModel(ParameterInfo info)
    {
        Info = info;
    }

    public ParameterInfo Info { get; }

    public string Name => Info.Name;

    public string Description => ParameterCatalog.Describe(Info);

    /// <summary>Read-only parameters (and ElementId values) can be exported for reference but are never written back.</summary>
    public bool IsReadOnly => !ParameterCatalog.IsWritable(Info);

    /// <summary>Tells two parameters with the same name apart: "Built-in: DOOR_HEIGHT", "Shared: &lt;guid&gt;", "Project parameter".</summary>
    public string Identity => ParamKey.KindOf(Info.Key) switch
    {
        "BIP" => "Built-in: " + Info.Key[ParamKey.BuiltInPrefix.Length..],
        "SP" => "Shared: " + Info.Key[ParamKey.SharedPrefix.Length..],
        _ => "Project or family parameter (matched by name)",
    };

    [ObservableProperty]
    private bool _isChecked;
}
