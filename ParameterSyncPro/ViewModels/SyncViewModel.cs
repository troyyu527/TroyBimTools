using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParameterSyncPro.Models;
using ParameterSyncPro.Services;

namespace ParameterSyncPro.ViewModels;

/// <summary>
/// The Sync window's state and actions. Revit is reached only through IRevitGateway, so the window stays
/// modeless and the view model is tested with a fake.
/// </summary>
public partial class SyncViewModel : ObservableObject
{
    private readonly IRevitGateway _revit;
    private readonly IWorkbookService _workbook;
    private readonly Action<string> _writeLog;

    /// <summary>Each category's parameter rows once loaded, so ticks survive switching between categories.</summary>
    private readonly Dictionary<string, IReadOnlyList<ParameterChoiceViewModel>> _parameters = new();

    public SyncViewModel(IRevitGateway revit, IWorkbookService workbook, IUserPrompts prompts, Action<string>? writeLog = null)
    {
        _revit = revit;
        _workbook = workbook;
        Prompts = prompts;
        _writeLog = writeLog ?? (_ => { });
    }

    /// <summary>Settable so the unattended in-Revit checks can answer the dialogs.</summary>
    internal IUserPrompts Prompts { get; set; }

    /// <summary>The window's log (F9): one line per export, import or sync; also written to the log file.</summary>
    public ObservableCollection<string> LogLines { get; } = new();

    private void Log(string line)
    {
        string stamped = $"{DateTime.Now:HH:mm:ss}  {line}";
        LogLines.Insert(0, stamped);
        _writeLog(line);
    }

    /// <summary>
    /// Export (F3): asks where to save, reads each chosen category through the ExternalEvent (one request per
    /// category, so Cancel takes effect between them and Revit stays responsive), then writes the workbook
    /// off Revit's thread.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExport), IncludeCancelCommand = true)]
    private async Task ExportAsync(CancellationToken cancel)
    {
        var selection = Selection.Where(s => s.Parameters.Count > 0).ToList();
        string? path = Prompts.AskSavePath($"Parameter Sync {DateTime.Now:yyyy-MM-dd}.xlsx");
        if (path is null)
        {
            Status = "Export cancelled.";
            return;
        }

        IsBusy = true;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var sheets = new List<CategorySheet>();
            for (int i = 0; i < selection.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                Status = $"Reading {selection[i].Category.Name} ({i + 1} of {selection.Count})…";
                sheets.Add(await _revit.ReadSheetAsync(selection[i].Category, selection[i].Parameters));
            }

            cancel.ThrowIfCancellationRequested();
            Status = "Writing the workbook…";
            await Task.Run(() => _workbook.Export(path, sheets), cancel);

            string counts = string.Join(", ", sheets.Select(s => $"{s.Category.Name} {s.Rows.Count}"));
            Status = $"Exported {sheets.Sum(s => s.Rows.Count)} rows in {watch.Elapsed.TotalSeconds:0.0} s to {path}.";
            Log($"Export: {counts} → {path} ({watch.Elapsed.TotalSeconds:0.0} s)");
        }
        catch (OperationCanceledException)
        {
            Status = "Export cancelled; no file written.";
            Log("Export cancelled");
        }
        catch (Exception ex)
        {
            Status = "Export failed: " + ex.Message;
            Log("Export failed: " + ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanExport() => !IsBusy && Selection.Any(s => s.Parameters.Count > 0);

    public ObservableCollection<CategoryChoiceViewModel> Categories { get; } = new();

    /// <summary>The selected category's instance parameters that match the search.</summary>
    public ObservableCollection<ParameterChoiceViewModel> InstanceParameters { get; } = new();

    /// <summary>The selected category's type parameters that match the search.</summary>
    public ObservableCollection<ParameterChoiceViewModel> TypeParameters { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCategoriesCommand), nameof(ExportCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private CategoryChoiceViewModel? _selectedCategory;

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private string _status = "Press Load to list the model's categories.";

    /// <summary>The chosen categories and, for each, the ticked parameters (what Export will write).</summary>
    public IReadOnlyList<(CategoryInfo Category, IReadOnlyList<ParameterInfo> Parameters)> Selection =>
        Categories.Where(c => c.IsChecked)
            .Select(c => (c.Info, (IReadOnlyList<ParameterInfo>)(_parameters.TryGetValue(c.Info.BuiltInCategory, out var rows)
                ? rows.Where(r => r.IsChecked).Select(r => r.Info).ToList()
                : new List<ParameterInfo>())))
            .ToList();

    private bool CanRun() => !IsBusy;

    /// <summary>Lists the model's categories with counts (F2).</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task LoadCategoriesAsync() => RunAsync(async () =>
    {
        IReadOnlyList<CategoryInfo> categories = await _revit.GetCategoriesAsync();
        _parameters.Clear();
        Categories.Clear();
        foreach (CategoryInfo category in categories)
        {
            var row = new CategoryChoiceViewModel(category);
            row.PropertyChanged += (_, _) => ExportCommand.NotifyCanExecuteChanged();
            Categories.Add(row);
        }

        SelectedCategory = null;
        return $"{categories.Count} categories with elements.";
    });

    partial void OnSelectedCategoryChanged(CategoryChoiceViewModel? value)
    {
        // Clear (or show, if already loaded) at once, so the previous category's rows never stay on screen
        // while this one loads, where a tick would land on the wrong category.
        ShowParameters();
        if (value is not null)
        {
            _ = RunAsync(async () =>
            {
                IReadOnlyList<ParameterChoiceViewModel> rows = await RowsFor(value);
                if (SelectedCategory != value)
                {
                    return Status; // the user moved on while this one loaded; its rows are kept for later
                }

                ShowParameters();
                return $"{value.Info.Name}: {rows.Count(r => !r.Info.IsType)} instance and {rows.Count(r => r.Info.IsType)} type parameters.";
            });
        }
    }

    partial void OnSearchTextChanged(string value) => ShowParameters();

    /// <summary>The category's parameter rows, read from Revit the first time.</summary>
    private async Task<IReadOnlyList<ParameterChoiceViewModel>> RowsFor(CategoryChoiceViewModel category)
    {
        if (!_parameters.TryGetValue(category.Info.BuiltInCategory, out IReadOnlyList<ParameterChoiceViewModel>? rows))
        {
            IReadOnlyList<ParameterInfo> infos = await _revit.GetParametersAsync(category.Info.BuiltInCategory);
            rows = infos.Select(i => new ParameterChoiceViewModel(i)).ToList();
            foreach (ParameterChoiceViewModel row in rows)
            {
                row.PropertyChanged += (_, e) => OnParameterTicked(category, row, e);
            }

            _parameters[category.Info.BuiltInCategory] = rows;
        }

        return rows;
    }

    private void OnParameterTicked(CategoryChoiceViewModel category, ParameterChoiceViewModel row, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ParameterChoiceViewModel.IsChecked))
        {
            return;
        }

        category.ChosenParameters = _parameters[category.Info.BuiltInCategory].Count(r => r.IsChecked);
        if (row.IsChecked)
        {
            category.IsChecked = true; // ticking a parameter chooses its category
        }

        OnPropertyChanged(nameof(Selection));
        ExportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Fills the two parameter lists from the selected category and the search text.</summary>
    private void ShowParameters()
    {
        InstanceParameters.Clear();
        TypeParameters.Clear();
        if (SelectedCategory is null || !_parameters.TryGetValue(SelectedCategory.Info.BuiltInCategory, out var rows))
        {
            return;
        }

        var shown = ParameterCatalog.Search(rows.Select(r => r.Info), SearchText).ToHashSet();
        foreach (ParameterChoiceViewModel row in rows.Where(r => shown.Contains(r.Info)))
        {
            (row.Info.IsType ? TypeParameters : InstanceParameters).Add(row);
        }
    }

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
