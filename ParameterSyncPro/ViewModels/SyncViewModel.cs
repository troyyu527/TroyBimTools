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

    private readonly ProfileStore _profiles;

    public SyncViewModel(IRevitGateway revit, IWorkbookService workbook, IUserPrompts prompts, Action<string>? writeLog = null,
        ProfileStore? profiles = null)
    {
        _revit = revit;
        _workbook = workbook;
        Prompts = prompts;
        _writeLog = writeLog ?? (_ => { });
        _profiles = profiles ?? new ProfileStore();
    }

    /// <summary>The workbook last exported or imported, shown at the top of the window.</summary>
    [ObservableProperty]
    private string _workbookPath = "";

    /// <summary>Progress of the running export or import, 0–100; the sync itself shows an indeterminate bar.</summary>
    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private bool _isProgressIndeterminate;

    /// <summary>Every ticked parameter of every category, with its Excel column name (the mapping, F10).</summary>
    public ObservableCollection<ParameterChoiceViewModel> Mapping { get; } = new();

    private void RefreshMapping()
    {
        Mapping.Clear();
        foreach (CategoryChoiceViewModel category in Categories.Where(c => c.IsChecked))
        {
            if (_parameters.TryGetValue(category.Info.BuiltInCategory, out var rows))
            {
                foreach (ParameterChoiceViewModel row in rows.Where(r => r.IsChecked))
                {
                    Mapping.Add(row);
                }
            }
        }
    }

    /// <summary>The ticked rows' own column names by column id, for one category.</summary>
    private Dictionary<string, string> CustomNames(string builtInCategory) =>
        _parameters.TryGetValue(builtInCategory, out var rows)
            ? rows.Where(r => r.IsChecked && !string.IsNullOrWhiteSpace(r.ExcelColumn))
                .ToDictionary(r => SheetLayout.ColumnId(r.Info.Key, r.Info.IsType), r => r.ExcelColumn)
            : new Dictionary<string, string>();

    /// <summary>Saves the chosen categories, parameters and column names as a profile (F10).</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task SaveProfileAsync() => RunAsync(() =>
    {
        string? path = Prompts.AskSavePath("Parameter Sync profile.json", FileKind.Profile);
        if (path is null)
        {
            return Task.FromResult("Save profile cancelled.");
        }

        var categories = Categories.Where(c => c.IsChecked && _parameters.ContainsKey(c.Info.BuiltInCategory))
            .Select(c => new ProfileCategory(c.Info.BuiltInCategory, c.Info.Name, _parameters[c.Info.BuiltInCategory]
                .Where(r => r.IsChecked)
                .Select(r => new ProfileParameter(r.Info.Key, r.Info.IsType, r.Info.Name,
                    string.IsNullOrWhiteSpace(r.ExcelColumn) ? null : r.ExcelColumn.Trim()))
                .ToList()))
            .Where(c => c.Parameters.Count > 0)
            .ToList();
        var profile = new MappingProfile(MappingProfile.CurrentSchema, System.IO.Path.GetFileNameWithoutExtension(path), categories);
        _profiles.Save(path, profile);
        Log($"Profile saved: {path} ({categories.Count} categories, {categories.Sum(c => c.Parameters.Count)} parameters)");
        return Task.FromResult($"Profile saved to {path}.");
    });

    /// <summary>
    /// Loads a profile (F10): ticks its categories and parameters and restores the column names. Categories
    /// or parameters this model doesn't have are reported, not treated as errors.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task LoadProfileAsync() => RunAsync(async () =>
    {
        string? path = Prompts.AskOpenPath(FileKind.Profile);
        if (path is null)
        {
            return "Load profile cancelled.";
        }

        MappingProfile profile = _profiles.Load(path);
        if (Categories.Count == 0)
        {
            await LoadCategoriesCore();
        }

        foreach (CategoryChoiceViewModel category in Categories)
        {
            category.IsChecked = false;
            if (_parameters.TryGetValue(category.Info.BuiltInCategory, out var rows))
            {
                foreach (ParameterChoiceViewModel row in rows)
                {
                    row.IsChecked = false;
                    row.ExcelColumn = "";
                }
            }
        }

        var missing = new List<string>();
        int restored = 0;
        foreach (ProfileCategory saved in profile.Categories)
        {
            CategoryChoiceViewModel? category = Categories.FirstOrDefault(c => c.Info.BuiltInCategory == saved.BuiltInCategory);
            if (category is null)
            {
                missing.Add($"{saved.Name}: no elements in this model");
                continue;
            }

            IReadOnlyList<ParameterChoiceViewModel> rows = await RowsFor(category);
            var (found, gone) = MappingProfile.Match(saved, rows.Select(r => r.Info).ToList());
            missing.AddRange(gone);
            foreach ((ParameterInfo parameter, string? column) in found)
            {
                ParameterChoiceViewModel row = rows.First(r => r.Info == parameter);
                row.ExcelColumn = column ?? "";
                row.IsChecked = true;
                restored++;
            }
        }

        RefreshMapping();
        ShowParameters();
        Log($"Profile loaded: {System.IO.Path.GetFileName(path)} — {restored} parameter(s)" +
            (missing.Count > 0 ? $"; not in this model: {string.Join("; ", missing)}" : ""));
        return missing.Count == 0 ? $"Profile \"{profile.Name}\" loaded: {restored} parameter(s)."
            : $"Profile \"{profile.Name}\" loaded: {restored} parameter(s); {missing.Count} not in this model (see the log).";
    });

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
        string? path = Prompts.AskSavePath($"Parameter Sync {DateTime.Now:yyyy-MM-dd}.xlsx", FileKind.Workbook);
        if (path is null)
        {
            Status = "Export cancelled.";
            return;
        }

        IsBusy = true;
        Progress = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var sheets = new List<CategorySheet>();
            for (int i = 0; i < selection.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                Status = $"Reading {selection[i].Category.Name} ({i + 1} of {selection.Count})…";
                CategorySheet sheet = await _revit.ReadSheetAsync(selection[i].Category, selection[i].Parameters);
                Dictionary<string, string> names = CustomNames(selection[i].Category.BuiltInCategory);
                sheets.Add(sheet with { Columns = sheet.Columns.Select(c => c with { CustomName = names.GetValueOrDefault(c.Id) }).ToList() });
                Progress = 90.0 * (i + 1) / selection.Count;
            }

            cancel.ThrowIfCancellationRequested();
            Status = "Writing the workbook…";
            await Task.Run(() => _workbook.Export(path, sheets), cancel);
            Progress = 100;
            WorkbookPath = path;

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

    private IReadOnlyList<PreviewRowViewModel> _allPreview = Array.Empty<PreviewRowViewModel>();

    /// <summary>The preview rows that pass the filters (F4).</summary>
    public ObservableCollection<PreviewRowViewModel> PreviewRows { get; } = new();

    /// <summary>The imported sheets, for the sheet filter ("All sheets" first).</summary>
    public ObservableCollection<string> PreviewSheets { get; } = new();

    [ObservableProperty]
    private string _previewSheet = AllSheets;

    [ObservableProperty]
    private bool _showUnchanged;

    [ObservableProperty]
    private string _previewCounts = "";

    public const string AllSheets = "All sheets";

    partial void OnPreviewSheetChanged(string value) => ApplyPreviewFilter();

    partial void OnShowUnchangedChanged(bool value) => ApplyPreviewFilter();

    /// <summary>
    /// Import (F4): reads the workbook, asks the model for each sheet's elements by UniqueId, and lists every
    /// difference. It changes nothing in the model (N2): applying is a separate, confirmed step.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ImportAsync() => RunAsync(async () =>
    {
        string? path = Prompts.AskOpenPath(FileKind.Workbook);
        if (path is null)
        {
            return "Import cancelled.";
        }

        Progress = 0;
        var problems = new List<string>();
        IReadOnlyList<ImportedSheet> sheets = await Task.Run(() => _workbook.Read(path, problems));
        Progress = 20;
        var rows = new List<DiffRow>();
        for (int i = 0; i < sheets.Count; i++)
        {
            ImportedSheet sheet = sheets[i];
            Status = $"Comparing {sheet.Name}…";
            ModelSide model = await _revit.ReadModelSideAsync(sheet.Rows.Select(r => r.UniqueId).ToList(),
                sheet.Columns.Select(c => (c.Key, c.IsType)).ToList());
            rows.AddRange(DiffBuilder.Build(sheet, model, System.Globalization.CultureInfo.CurrentCulture));
            Progress = 20 + 80.0 * (i + 1) / sheets.Count;
        }

        Progress = 100;
        WorkbookPath = path;

        _allPreview = rows.Select(r => new PreviewRowViewModel(r)).ToList();
        PreviewSheets.Clear();
        PreviewSheets.Add(AllSheets);
        foreach (string name in sheets.Select(s => s.Name))
        {
            PreviewSheets.Add(name);
        }

        PreviewSheet = AllSheets;
        ApplyPreviewFilter();
        string summary = string.Join(", ", rows.GroupBy(r => r.Status).OrderBy(g => g.Key).Select(g => $"{g.Count()} {new PreviewRowViewModel(g.First()).Status}"));
        Log($"Import: {System.IO.Path.GetFileName(path)} — {summary}" + (problems.Count > 0 ? $"; {string.Join(" ", problems)}" : ""));
        return problems.Count == 0 ? $"Imported {sheets.Count} sheet(s): {summary}. Nothing has changed yet."
            : $"Imported with problems: {string.Join(" ", problems)}";
    });

    /// <summary>Shows the rows of the chosen sheet; unchanged (OK) rows only when asked, so the differences stand out.</summary>
    private void ApplyPreviewFilter()
    {
        PreviewRows.Clear();
        foreach (PreviewRowViewModel row in _allPreview.Where(r =>
                     (PreviewSheet == AllSheets || r.Sheet == PreviewSheet) && (ShowUnchanged || r.Diff.Status != DiffStatus.Ok)))
        {
            PreviewRows.Add(row);
        }

        ApplyCommand.NotifyCanExecuteChanged();
        var counts = _allPreview.GroupBy(r => r.Diff.Status).ToDictionary(g => g.Key, g => g.Count());
        PreviewCounts = $"{counts.GetValueOrDefault(DiffStatus.Update)} update · {counts.GetValueOrDefault(DiffStatus.Ok)} OK · " +
                        $"{counts.GetValueOrDefault(DiffStatus.InvalidValue)} invalid · {counts.GetValueOrDefault(DiffStatus.ReadOnly)} read-only · " +
                        $"{counts.GetValueOrDefault(DiffStatus.NotFound)} not found · {counts.GetValueOrDefault(DiffStatus.TypeConflict)} type conflict" +
                        (counts.ContainsKey(DiffStatus.DuplicateRow) ? $" · {counts[DiffStatus.DuplicateRow]} duplicate row" : "");
    }

    /// <summary>The preview rows that will be applied: ticked updates.</summary>
    public IReadOnlyList<DiffRow> TickedUpdates => _allPreview.Where(r => r.IsChecked && r.CanApply).Select(r => r.Diff).ToList();

    /// <summary>The last sync's result, for the checks and the status line.</summary>
    public SyncResult? LastSync { get; private set; }

    /// <summary>
    /// Execute sync (F6): applies only the ticked updates, after the user confirms (N2), in one undoable
    /// action. The preview is then cleared: it no longer describes the model, so the user imports again.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => RunAsync(async () =>
    {
        SyncPlan plan = SyncPlan.From(TickedUpdates);
        if (plan.Targets.Count == 0)
        {
            return "Nothing ticked to apply.";
        }

        string question = $"Apply {plan.ValueCount} change(s) to {plan.Targets.Count} element(s)/type(s)?\n\n" +
                          "They are applied as one action: one Undo in Revit reverts them all.";
        if (!Prompts.Confirm(question))
        {
            return "Sync cancelled; nothing changed.";
        }

        Status = $"Applying {plan.ValueCount} change(s)…";
        IsProgressIndeterminate = true;
        SyncResult result;
        try
        {
            result = await _revit.ApplyAsync(plan);
        }
        finally
        {
            IsProgressIndeterminate = false;
        }

        Progress = 100;
        LastSync = result;
        Log($"Sync: {result.Summary} ({result.DurationMs} ms; {result.Detail})");
        foreach (SyncFailure failure in result.Failures)
        {
            Log($"  failed: {failure.Target} — {failure.Reason}");
        }

        _allPreview = Array.Empty<PreviewRowViewModel>();
        ApplyPreviewFilter();
        return result.Summary + " Import the workbook again to compare.";
    });

    private bool CanApply() => !IsBusy && _allPreview.Any(r => r.CanApply);

    public ObservableCollection<CategoryChoiceViewModel> Categories { get; } = new();

    /// <summary>The selected category's instance parameters that match the search.</summary>
    public ObservableCollection<ParameterChoiceViewModel> InstanceParameters { get; } = new();

    /// <summary>The selected category's type parameters that match the search.</summary>
    public ObservableCollection<ParameterChoiceViewModel> TypeParameters { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCategoriesCommand), nameof(ExportCommand), nameof(ImportCommand), nameof(ApplyCommand),
        nameof(SaveProfileCommand), nameof(LoadProfileCommand))]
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
    private Task LoadCategoriesAsync() => RunAsync(LoadCategoriesCore);

    private async Task<string> LoadCategoriesCore()
    {
        IReadOnlyList<CategoryInfo> categories = await _revit.GetCategoriesAsync();
        _parameters.Clear();
        Categories.Clear();
        Mapping.Clear();
        foreach (CategoryInfo category in categories)
        {
            var row = new CategoryChoiceViewModel(category);
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CategoryChoiceViewModel.IsChecked))
                {
                    RefreshMapping();
                }

                ExportCommand.NotifyCanExecuteChanged();
                SaveProfileCommand.NotifyCanExecuteChanged();
            };
            Categories.Add(row);
        }

        SelectedCategory = null;
        return $"{categories.Count} categories with elements.";
    }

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
            rows = infos.Select(i => new ParameterChoiceViewModel(i, category.Info.Name)).ToList();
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
        RefreshMapping();
        ExportCommand.NotifyCanExecuteChanged();
        SaveProfileCommand.NotifyCanExecuteChanged();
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
