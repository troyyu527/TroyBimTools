using CommunityToolkit.Mvvm.ComponentModel;
using ParameterSyncPro.Models;

namespace ParameterSyncPro.ViewModels;

/// <summary>
/// A row of the parameter picker and, once ticked, of the mapping list: name, kind and unit, read-only
/// state, whether it is ticked, and the Excel column name it is exported under (F10).
/// </summary>
public partial class ParameterChoiceViewModel : ObservableObject
{
    public ParameterChoiceViewModel(ParameterInfo info, string categoryName = "")
    {
        Info = info;
        CategoryName = categoryName;
    }

    public ParameterInfo Info { get; }

    public string CategoryName { get; }

    public string Name => Info.Name;

    public string Kind => Info.IsType ? "Type" : "Instance";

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

    /// <summary>The column name used when it is left blank: the parameter's name, "(type)" for type parameters.</summary>
    public string DefaultColumn => Info.Name + (Info.IsType ? " (type)" : "");

    [ObservableProperty]
    private bool _isChecked;

    /// <summary>The user's own Excel column name; blank uses <see cref="DefaultColumn"/>. The unit is added on export.</summary>
    [ObservableProperty]
    private string _excelColumn = "";
}
