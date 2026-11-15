using CommunityToolkit.Mvvm.ComponentModel;
using ParameterSyncPro.Models;

namespace ParameterSyncPro.ViewModels;

/// <summary>A row of the preview grid (F4): what changes, its status, and whether it will be applied.</summary>
public partial class PreviewRowViewModel : ObservableObject
{
    public PreviewRowViewModel(DiffRow diff)
    {
        Diff = diff;
        _isChecked = diff.Status == DiffStatus.Update; // only updates can be applied; they start ticked
    }

    public DiffRow Diff { get; }

    public bool CanApply => Diff.Status == DiffStatus.Update;

    public string Sheet => Diff.Sheet;

    public string Element => Diff.ElementId is { } id ? $"{id}" : Diff.UniqueId;

    public string FamilyAndType => Diff.FamilyName is null ? "" : $"{Diff.FamilyName}: {Diff.TypeName}";

    public string Parameter => Diff.Parameter is { IsType: true } ? $"{Diff.ColumnHeader} — {Diff.Instances} instance(s)" : Diff.ColumnHeader;

    public string RevitValue => ValueParser.Show(Diff.Current);

    public string ExcelValue => Diff.NewValue is { } v ? ValueParser.Show(v) : "";

    public string Status => Diff.Status switch
    {
        DiffStatus.Ok => "OK",
        DiffStatus.Update => "Update",
        DiffStatus.InvalidValue => "Invalid value",
        DiffStatus.ReadOnly => "Read-only",
        DiffStatus.NotFound => "Not found",
        DiffStatus.TypeConflict => "Type conflict",
        DiffStatus.DuplicateRow => "Duplicate row",
        _ => Diff.Status.ToString(),
    };

    public string Message => Diff.Message ?? "";

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value)
    {
        if (value && !CanApply)
        {
            IsChecked = false; // only updates can be ticked
        }
    }
}
