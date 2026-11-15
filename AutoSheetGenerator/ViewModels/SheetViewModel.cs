using System.Collections.ObjectModel;
using AutoSheetGenerator.Models;
using AutoSheetGenerator.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutoSheetGenerator.ViewModels;

/// <summary>
/// The Auto-Sheet Generator window's state and actions. Revit is reached only through IRevitGateway, so the
/// window stays modeless and the view model is tested with a fake.
/// </summary>
public partial class SheetViewModel : ObservableObject
{
    private readonly IRevitGateway _revit;

    public SheetViewModel(IRevitGateway revit)
    {
        _revit = revit;
    }

    /// <summary>The project as last read: title blocks, sheets, views.</summary>
    [ObservableProperty]
    private ProjectSnapshot? _project;

    public ObservableCollection<TitleBlockInfo> TitleBlocks { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateSheetCommand))]
    private TitleBlockInfo? _titleBlock;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateSheetCommand))]
    private string _sheetNumber = "";

    [ObservableProperty]
    private string _sheetName = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadProjectCommand), nameof(CreateSheetCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _status = "Press Read project to load the title blocks and sheets.";

    private bool CanRun() => !IsBusy;

    /// <summary>Reads title blocks, sheets and views of the active document.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ReadProjectAsync() => RunAsync(async () =>
    {
        Project = await _revit.ReadProjectAsync();
        TitleBlocks.Clear();
        foreach (TitleBlockInfo tb in Project.TitleBlocks)
        {
            TitleBlocks.Add(tb);
        }

        TitleBlock = TitleBlocks.FirstOrDefault();
        return $"{Project.TitleBlocks.Count} title block type(s), {Project.Sheets.Count} sheet(s), {Project.Views.Count} view(s).";
    });

    private bool CanCreate() => !IsBusy && TitleBlock is not null && !string.IsNullOrWhiteSpace(SheetNumber);

    /// <summary>Step 1 spike: creates one sheet through the ExternalEvent.</summary>
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private Task CreateSheetAsync() => RunAsync(async () =>
    {
        long id = await _revit.CreateSheetAsync(SheetNumber.Trim(), SheetName.Trim(), TitleBlock!.Id);
        return $"Created sheet {SheetNumber.Trim()} (id {id}).";
    });

    /// <summary>Runs an action with the busy flag; its result or error goes to the status line.</summary>
    private async Task RunAsync(Func<Task<string>> action)
    {
        IsBusy = true;
        try
        {
            Status = await action();
        }
        catch (Exception ex)
        {
            Status = "Failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
