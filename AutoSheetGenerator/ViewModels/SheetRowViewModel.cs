using AutoSheetGenerator.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AutoSheetGenerator.ViewModels;

/// <summary>A row of the live preview (F3): what the list asks for, what will happen, and whether it is ticked.</summary>
public partial class SheetRowViewModel : ObservableObject
{
    public SheetRowViewModel(ValidatedRow row, bool isChecked)
    {
        Row = row;
        _isChecked = isChecked && row.CanRun;
    }

    public ValidatedRow Row { get; }

    public int RowNumber => Row.Request.RowNumber;

    public string Number => Row.Request.Number;

    public string Name => Row.Request.Name;

    /// <summary>The title block it will get ("Family : Type"), or what the list asked for if it wasn't found.</summary>
    public string TitleBlock => Row.TitleBlock?.FullName ?? Row.Request.TitleBlock;

    public string Views => string.Join("; ", Row.ViewsToPlace.Select(v => v.Name));

    public bool CanRun => Row.CanRun;

    public string Status => StatusText(Row.Status);

    /// <summary>Why: every problem or warning of the row.</summary>
    public string Message => string.Join("; ", Row.Messages);

    /// <summary>"ok", "warning" or "problem", for the status color.</summary>
    public string Severity => Row.Status switch
    {
        RowStatus.Ready => "ok",
        RowStatus.Unchanged => "neutral",
        RowStatus.WillUpdate or RowStatus.ReadyWithWarnings => "warning",
        _ => "problem",
    };

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value)
    {
        if (value && !CanRun)
        {
            IsChecked = false; // a blocked row can't be ticked
        }
    }

    public static string StatusText(RowStatus status) => status switch
    {
        RowStatus.Ready => "Ready",
        RowStatus.WillUpdate => "Will update",
        RowStatus.ReadyWithWarnings => "Ready (warnings)",
        RowStatus.DuplicateInList => "Duplicate in list",
        RowStatus.NumberExists => "Number exists",
        RowStatus.InvalidCharacters => "Invalid characters",
        RowStatus.TitleBlockNotFound => "Title block not found",
        RowStatus.Unchanged => "Unchanged",
        _ => status.ToString(),
    };
}
