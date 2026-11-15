using System.Collections.ObjectModel;
using AutoSheetGenerator.Models;
using AutoSheetGenerator.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutoSheetGenerator.ViewModels;

/// <summary>A choice in a column drop-down: the column's index (-1 = not used) and its header.</summary>
public sealed record ColumnOption(int Index, string Label);

/// <summary>
/// The Auto-Sheet Generator window's state and actions: load a list, map its columns, set the global values
/// and options, and see every row validated against the project before anything changes (F2–F5, N2).
/// Revit is reached only through IRevitGateway, so the view model is tested with fakes.
/// </summary>
public partial class SheetViewModel : ObservableObject
{
    public const string AllStatuses = "All rows";

    private readonly IRevitGateway _revit;
    private readonly ISheetListSource _lists;
    private SheetTable? _table;
    private IReadOnlyList<SheetRowViewModel> _allRows = Array.Empty<SheetRowViewModel>();

    /// <summary>Rows the user unticked, by row number, so a revalidation keeps their choice.</summary>
    private readonly HashSet<int> _unticked = new();

    private bool _suspendValidation;

    private readonly Action<string> _writeLog;
    private readonly SheetListTemplate _template = new();

    public SheetViewModel(IRevitGateway revit, ISheetListSource lists, IUserPrompts prompts, Action<string>? writeLog = null)
    {
        _revit = revit;
        _lists = lists;
        Prompts = prompts;
        _writeLog = writeLog ?? (_ => { });
    }

    /// <summary>What the empty preview says (shown only while no list is loaded).</summary>
    public string EmptyHint => _table is null
        ? "Step 1: get a sheet list (right).\n\"Start from this model\" writes this model's drawing register to Excel: edit it, add rows for new sheets, load it back.\n\"Blank template\" starts an empty list; \"Browse…\" loads your own .xlsx or .csv."
        : "The list is loaded, but its Sheet Number, Sheet Name and Title Block columns aren't all chosen (Column mapping, right).";

    /// <summary>Where the user is: 1 get a list, 2 check it, 3 create, 4 export (the strip at the top).</summary>
    public int CurrentStep => _table is null ? 1 : IsRunning ? 3 : LastRun is null ? 2 : 4;

    partial void OnIsRunningChanged(bool value) => OnPropertyChanged(nameof(CurrentStep));

    /// <summary>
    /// Start from this model: writes the model's drawing register (every sheet with its title block, views,
    /// Drawn By, Checked By, then blank rows), turns on "Update sheets whose number exists" and loads it. Rows
    /// left as they are show Unchanged and do nothing; edited rows update their sheet; new rows create sheets.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task StartFromModelAsync() => RunAsync(async () =>
    {
        if (Project is null)
        {
            await ReadProjectCore();
        }

        string? path = Prompts.AskNewListPath($"Drawing register - {Project!.ModelTitle}.xlsx");
        if (path is null)
        {
            return "Cancelled.";
        }

        await Task.Run(() => _template.WriteRegister(path, Project!));
        Log($"Drawing register written: {path} ({Project!.Sheets.Count} sheets)");
        _suspendValidation = true;
        UpdateExisting = true; // the register's rows are the model's own sheets
        _suspendValidation = false;
        string loaded = await LoadFrom(path);
        return $"{loaded} Edit it in Excel (rename, add rows for new sheets), save, then Browse… to load it again.";
    });

    /// <summary>Whether the preview grid has nothing to show.</summary>
    public bool IsEmpty => Rows.Count == 0 && StatusFilter == AllStatuses;

    /// <summary>
    /// New list… : writes a starter list for this model (headers, three example rows with its real title
    /// block and free views, and a second worksheet listing all title blocks and unplaced views), then loads it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task NewListAsync() => RunAsync(async () =>
    {
        if (Project is null)
        {
            await ReadProjectCore();
        }

        string? path = Prompts.AskNewListPath($"Sheet list template - {Project!.ModelTitle}.xlsx");
        if (path is null)
        {
            return "New list cancelled.";
        }

        await Task.Run(() => _template.Write(path, Project!));
        Log($"New list written: {path}");
        return await LoadFrom(path) + " Fill it in (Excel), then Browse… to load it again.";
    });

    /// <summary>Settable so the unattended in-Revit checks can answer the dialogs.</summary>
    internal IUserPrompts Prompts { get; set; }

    [ObservableProperty]
    private ProjectSnapshot? _project;

    [ObservableProperty]
    private string _sourcePath = "";

    public ObservableCollection<ColumnOption> Columns { get; } = new();

    public ObservableCollection<TitleBlockInfo?> TitleBlocks { get; } = new();

    [ObservableProperty]
    private int _numberColumn = -1;

    [ObservableProperty]
    private int _nameColumn = -1;

    [ObservableProperty]
    private int _titleBlockColumn = -1;

    [ObservableProperty]
    private int _viewsColumn = -1;

    /// <summary>The title block for rows whose title block isn't found (F4); null = such rows are blocked.</summary>
    [ObservableProperty]
    private TitleBlockInfo? _defaultTitleBlock;

    /// <summary>Update the name and parameters of sheets whose number exists, instead of refusing them (F7).</summary>
    [ObservableProperty]
    private bool _updateExisting;

    // Global values for Project Information (F5), filled in from the project when it is read.
    [ObservableProperty]
    private string _projectNumber = "";

    [ObservableProperty]
    private string _projectName = "";

    [ObservableProperty]
    private string _clientName = "";

    [ObservableProperty]
    private string _issueDate = "";

    [ObservableProperty]
    private bool _writeProjectInformation;

    public ObservableCollection<SheetRowViewModel> Rows { get; } = new();

    public ObservableCollection<string> StatusFilters { get; } = new() { AllStatuses };

    [ObservableProperty]
    private string _statusFilter = AllStatuses;

    [ObservableProperty]
    private string _counts = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadProjectCommand), nameof(LoadListCommand), nameof(NewListCommand), nameof(StartFromModelCommand),
        nameof(StartCommand), nameof(ExportCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _status = "Read the project, then load a sheet list (.xlsx or .csv).";

    /// <summary>Every validated row, whatever the filter shows (for Start, and for the checks).</summary>
    public IReadOnlyList<SheetRowViewModel> AllRows => _allRows;

    partial void OnNumberColumnChanged(int value) => Revalidate();

    partial void OnNameColumnChanged(int value) => Revalidate();

    partial void OnTitleBlockColumnChanged(int value) => Revalidate();

    partial void OnViewsColumnChanged(int value) => Revalidate();

    partial void OnDefaultTitleBlockChanged(TitleBlockInfo? value) => Revalidate();

    partial void OnUpdateExistingChanged(bool value) => Revalidate();

    partial void OnStatusFilterChanged(string value) => ShowRows();

    private bool CanRun() => !IsBusy;

    /// <summary>Reads title blocks, sheets and views of the active document, and its Project Information.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ReadProjectAsync() => RunAsync(ReadProjectCore);

    private async Task<string> ReadProjectCore()
    {
        Project = await _revit.ReadProjectAsync();
        _suspendValidation = true;
        TitleBlocks.Clear();
        TitleBlocks.Add(null); // "(none)": rows with an unknown title block are blocked
        foreach (TitleBlockInfo tb in Project.TitleBlocks)
        {
            TitleBlocks.Add(tb);
        }

        ProjectNumber = Project.ProjectInformation.GetValueOrDefault("PROJECT_NUMBER") ?? "";
        ProjectName = Project.ProjectInformation.GetValueOrDefault("PROJECT_NAME") ?? "";
        ClientName = Project.ProjectInformation.GetValueOrDefault("CLIENT_NAME") ?? "";
        IssueDate = Project.ProjectInformation.GetValueOrDefault("PROJECT_ISSUE_DATE") ?? "";
        _suspendValidation = false;
        Revalidate();
        string read = $"{Project.ModelTitle}: {Project.TitleBlocks.Count} title block type(s), {Project.Sheets.Count} sheet(s), {Project.Views.Count} view(s).";
        Log("Project read: " + read);
        return _table is null ? read + " Next: get a sheet list (right): Start from this model…, Blank template… or Browse…." : read;
    }

    /// <summary>Loads a sheet list and guesses its column mapping (F2).</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task LoadListAsync() => RunAsync(async () =>
    {
        string? path = Prompts.AskSheetListPath();
        if (path is null)
        {
            return "Load cancelled.";
        }

        return await LoadFrom(path);
    });

    /// <summary>Reads a list (reading the project first if needed), guesses its mapping and validates every row.</summary>
    private async Task<string> LoadFrom(string path)
    {
        if (Project is null)
        {
            await ReadProjectCore();
        }

        _table = await Task.Run(() => _lists.Read(path));
        SourcePath = path;
        _unticked.Clear();
        ColumnMapping guess = ColumnMapping.Guess(_table.Headers);
        _suspendValidation = true;
        Columns.Clear();
        Columns.Add(new ColumnOption(-1, "(not used)"));
        for (int i = 0; i < _table.Headers.Count; i++)
        {
            Columns.Add(new ColumnOption(i, $"{ColumnLetter(i)} – {_table.Headers[i]}"));
        }

        (NumberColumn, NameColumn, TitleBlockColumn, ViewsColumn) = (guess.Number, guess.Name, guess.TitleBlock, guess.Views);
        _suspendValidation = false;
        Revalidate();
        Log($"List loaded: {path} ({_table.Rows.Count} rows; mapping {(guess.IsComplete ? "found" : "incomplete")})");
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(CurrentStep));
        return guess.IsComplete ? $"Loaded {_table.Rows.Count} row(s) from {System.IO.Path.GetFileName(path)}."
            : "Loaded; choose the Sheet Number, Sheet Name and Title Block columns.";
    }

    /// <summary>The mapping as chosen: the drop-downs, plus every other non-empty column as a sheet parameter.</summary>
    public ColumnMapping Mapping
    {
        get
        {
            ColumnMapping guess = ColumnMapping.Guess(_table?.Headers ?? Array.Empty<string>());
            int[] used = { NumberColumn, NameColumn, TitleBlockColumn, ViewsColumn };
            var parameters = (_table?.Headers ?? Array.Empty<string>())
                .Select((h, i) => (Header: h.Trim(), Index: i))
                .Where(c => c.Header.Length > 0 && !used.Contains(c.Index))
                .ToDictionary(c => c.Index, c => guess.Parameters.GetValueOrDefault(c.Index) ?? "NAME:" + c.Header);
            return new ColumnMapping(NumberColumn, NameColumn, TitleBlockColumn, ViewsColumn, parameters);
        }
    }

    /// <summary>Validates every row again (F3) — after loading, and whenever the mapping or an option changes.</summary>
    private void Revalidate()
    {
        if (_suspendValidation)
        {
            return;
        }

        foreach (SheetRowViewModel row in _allRows.Where(r => r.CanRun && !r.IsChecked))
        {
            _unticked.Add(row.RowNumber);
        }

        ColumnMapping mapping = Mapping;
        if (Project is null || _table is null || !mapping.IsComplete)
        {
            _allRows = Array.Empty<SheetRowViewModel>();
            ShowRows();
            return;
        }

        IReadOnlyList<ValidatedRow> validated = ValidationRules.Validate(mapping.Apply(_table), Project,
            new ValidationOptions(DefaultTitleBlock, UpdateExisting));
        _allRows = validated.Select(v => new SheetRowViewModel(v, !_unticked.Contains(v.Request.RowNumber))).ToList();
        foreach (SheetRowViewModel row in _allRows)
        {
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SheetRowViewModel.IsChecked))
                {
                    if (row.IsChecked)
                    {
                        _unticked.Remove(row.RowNumber);
                    }
                    else
                    {
                        _unticked.Add(row.RowNumber);
                    }

                    UpdateCounts();
                    StartCommand.NotifyCanExecuteChanged();
                }
            };
        }

        StartCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();

        string keep = StatusFilter;
        StatusFilters.Clear();
        StatusFilters.Add(AllStatuses);
        foreach (string status in _allRows.Select(r => r.Status).Distinct())
        {
            StatusFilters.Add(status);
        }

        StatusFilter = StatusFilters.Contains(keep) ? keep : AllStatuses;
        ShowRows();
    }

    private void ShowRows()
    {
        SelectedRow = null;
        Rows.Clear();
        foreach (SheetRowViewModel row in _allRows.Where(r => StatusFilter == AllStatuses || r.Status == StatusFilter))
        {
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyHint));

        UpdateCounts();
    }

    private void UpdateCounts()
    {
        if (_allRows.Count == 0)
        {
            Counts = "";
            return;
        }

        string byStatus = string.Join(" · ", _allRows.GroupBy(r => r.Row.Status).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.First().Status.ToLowerInvariant()}"));
        Counts = $"{_allRows.Count} rows: {byStatus} — {_allRows.Count(r => r.IsChecked)} ticked to run";
    }

    /// <summary>
    /// How many sheets one Revit call makes. 0 = all in one call: one undo step for the whole batch, but no
    /// progress and no Cancel while it runs. A number = progress and Cancel between groups, one undo step per group.
    /// </summary>
    [ObservableProperty]
    private int _chunkSize = SheetPlan.Automatic;

    /// <summary>The run-size choices the window offers; Automatic is the default (the user's choice, 2026-11-15).</summary>
    public IReadOnlyList<ColumnOption> ChunkSizes { get; } = new[]
    {
        new ColumnOption(SheetPlan.Automatic, $"Automatic: all at once below {SheetPlan.AutomaticGroupFromViews} views, else in groups"),
        new ColumnOption(0, "All at once: one Undo, no Cancel while it runs"),
        new ColumnOption(SheetPlan.GroupSize, $"In groups of {SheetPlan.GroupSize}: progress and Cancel, one Undo per group"),
    };

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private bool _isRunning;

    /// <summary>The batch log (F9): what was made, what failed and where a cancelled run stopped.</summary>
    public ObservableCollection<string> LogLines { get; } = new();

    /// <summary>The last run's result, for the checks.</summary>
    public BatchResult? LastRun { get; private set; }

    private void Log(string line)
    {
        LogLines.Insert(0, $"{DateTime.Now:HH:mm:ss}  {line}");
        _writeLog(line); // also the session log file
    }

    private bool CanStart() => !IsBusy && _allRows.Any(r => r.IsChecked && r.CanRun);

    /// <summary>
    /// Start batch generation (F6–F9): the ticked rows, in groups of <see cref="ChunkSize"/>; each group is one
    /// undo step. Cancel stops between groups: groups done stay, and the log says where it stopped. Afterwards
    /// the project is read again, so the preview shows the new state.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStart), IncludeCancelCommand = true)]
    private async Task StartAsync(CancellationToken cancel)
    {
        IReadOnlyDictionary<string, string>? projectValues = WriteProjectInformation
            ? new Dictionary<string, string>
            {
                ["BIP:PROJECT_NUMBER"] = ProjectNumber, ["BIP:PROJECT_NAME"] = ProjectName,
                ["BIP:CLIENT_NAME"] = ClientName, ["BIP:PROJECT_ISSUE_DATE"] = IssueDate,
            }.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value.Trim())
            : null;
        SheetPlan plan = SheetPlan.From(_allRows.Where(r => r.IsChecked).Select(r => r.Row), projectValues);
        IReadOnlyList<IReadOnlyList<SheetJob>> chunks = plan.Chunks(plan.ChunkSizeFor(ChunkSize));

        IsBusy = IsRunning = true;
        Progress = 0;
        BatchResult total = BatchResult.Empty;
        int done = 0;
        try
        {
            for (int i = 0; i < chunks.Count; i++)
            {
                if (cancel.IsCancellationRequested)
                {
                    Log($"Cancelled before {chunks[i][0].Label}; {done} of {plan.Jobs.Count} sheet(s) done, they stay");
                    break;
                }

                Status = $"Creating {chunks[i][0].Number}… ({done + 1}–{done + chunks[i].Count} of {plan.Jobs.Count})";
                string undo = chunks.Count == 1 ? RevitSheetWriter.UndoName : $"{RevitSheetWriter.UndoName} {i + 1} of {chunks.Count}";
                BatchResult part = await _revit.RunBatchAsync(chunks[i], i == 0 ? plan.ProjectInformation : null, undo);
                if (part.Detail.Length > 0)
                {
                    Log($"  {undo}: {part.Detail}");
                }

                total = total.Plus(part);
                done += chunks[i].Count;
                Progress = 100.0 * done / plan.Jobs.Count;
            }

            LastRun = total;
            OnPropertyChanged(nameof(CurrentStep));
            Log($"Batch: {total.Summary} in {total.DurationMs / 1000.0:0.0} s");
            foreach (string failure in total.Failures)
            {
                Log("  failed: " + failure);
            }

            foreach (string warning in total.Warnings)
            {
                Log("  warning: " + warning);
            }

            await ReadProjectCore();
            Status = total.Summary + (chunks.Count == 1 ? ". One Undo reverts the batch." : $". Undo reverts it in {chunks.Count} steps.");
        }
        catch (Exception ex)
        {
            Status = "Failed: " + ex.Message;
            Log("Batch failed: " + ex.Message);
        }
        finally
        {
            IsBusy = IsRunning = false;
        }
    }

    // Export (F10): formats, naming rule; plan questions P1/P2 defaults: one PDF per sheet, combined as an option.
    [ObservableProperty]
    private bool _exportPdf = true;

    [ObservableProperty]
    private bool _exportDwg;

    [ObservableProperty]
    private bool _combinePdf;

    [ObservableProperty]
    private string _namingRule = FileNameRule.Default;

    /// <summary>The last export's result, for the checks.</summary>
    public ExportResult? LastExport { get; private set; }

    /// <summary>The sheets Export writes: every row whose sheet is in the model (existing, or made by a run), with its file name.</summary>
    public IReadOnlyList<ExportItem> ExportItems
    {
        get
        {
            var rows = _allRows.Where(r => r.Row.ExistingSheet is not null).GroupBy(r => r.Row.ExistingSheet!.Id).Select(g => g.First()).ToList();
            IReadOnlyList<string> names = FileNameRule.ApplyAll(NamingRule, rows.Select(r => (r.Row.ExistingSheet!.Number, r.Row.ExistingSheet.Name,
                r.Row.ExistingSheet.Parameters.GetValueOrDefault("BIP:SHEET_CURRENT_REVISION"))));
            return rows.Select((r, i) => new ExportItem(r.Row.ExistingSheet!.Id, r.Row.ExistingSheet.Number, names[i])).ToList();
        }
    }

    private bool CanExport() => !IsBusy && (ExportPdf || ExportDwg) && ExportItems.Count > 0;

    /// <summary>
    /// Export (F10): the sheets of the list that are in the model, named by the rule, to a folder the user picks.
    /// Revit refuses exports in Viewer mode; each refusal is listed in the log.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportAsync() => RunAsync(async () =>
    {
        string? folder = Prompts.AskExportFolder();
        if (folder is null)
        {
            return "Export cancelled.";
        }

        IReadOnlyList<ExportItem> items = ExportItems;
        string combined = FileNameRule.Apply("{Number}", $"{Project?.ModelTitle ?? "Sheets"} combined", "", null);
        ExportResult result = await _revit.ExportAsync(folder, items, new ExportOptions(ExportPdf, ExportDwg, CombinePdf, combined));
        LastExport = result;
        Log($"Export of {items.Count} sheet(s) to {folder}: {result.Summary}");
        foreach (string failure in result.Failures)
        {
            Log("  failed: " + failure);
        }

        // One refusal of exporting as such says it all (e.g. Viewer mode); show it instead of a count.
        return result.Files.Count == 0 && result.Failures.Count == 1 ? result.Failures[0] : result.Summary + ".";
    });

    partial void OnExportPdfChanged(bool value) => ExportCommand.NotifyCanExecuteChanged();

    partial void OnExportDwgChanged(bool value) => ExportCommand.NotifyCanExecuteChanged();

    /// <summary>The row whose sheet the preview shows.</summary>
    [ObservableProperty]
    private SheetRowViewModel? _selectedRow;

    /// <summary>Revit's live view of the selected row's sheet when it exists (F11); disposed when the row changes.</summary>
    [ObservableProperty]
    private System.Windows.FrameworkElement? _previewHost;

    /// <summary>The layout sketch of the selected row when its sheet doesn't exist yet (F11).</summary>
    [ObservableProperty]
    private SheetSketch? _sketch;

    [ObservableProperty]
    private string _previewCaption = "Select a row to see its sheet.";

    /// <summary>How many live previews were created and disposed (the in-Revit check looks for leaks).</summary>
    internal (int Created, int Disposed) PreviewCounts { get; private set; }

    private int _previewRequest;

    partial void OnSelectedRowChanged(SheetRowViewModel? value) => _ = ShowPreviewAsync(value);

    /// <summary>
    /// Shows the row's sheet: Revit's live view if the sheet exists (an update row, or a row made by a run),
    /// otherwise the sketch of where its views will go. A slower earlier request never replaces a newer one.
    /// </summary>
    private async Task ShowPreviewAsync(SheetRowViewModel? row)
    {
        int request = ++_previewRequest;
        ClosePreview();
        Sketch = null;
        if (row is null)
        {
            PreviewCaption = "Select a row to see its sheet.";
            return;
        }

        long? sheetId = row.Row.ExistingSheet?.Id;
        if (sheetId is null)
        {
            Sketch = SheetSketch.For(row.Row);
            PreviewCaption = $"{row.Number} {row.Name}: layout sketch (the sheet isn't made yet)";
            return;
        }

        try
        {
            System.Windows.FrameworkElement preview = await _revit.CreateSheetPreviewAsync(sheetId.Value);
            PreviewCounts = (PreviewCounts.Created + 1, PreviewCounts.Disposed);
            if (request != _previewRequest)
            {
                Dispose(preview); // the user moved on while it was made
                return;
            }

            PreviewHost = preview;
            PreviewCaption = $"{row.Number} {row.Name}: live view of the sheet in the model (scroll to zoom, drag to pan)";
        }
        catch (Exception ex)
        {
            PreviewCaption = "Preview failed: " + ex.Message;
        }
    }

    /// <summary>Disposes the live preview (also called when the window closes).</summary>
    public void ClosePreview()
    {
        if (PreviewHost is { } old)
        {
            PreviewHost = null;
            Dispose(old);
        }
    }

    private void Dispose(System.Windows.FrameworkElement preview)
    {
        (preview as IDisposable)?.Dispose();
        PreviewCounts = (PreviewCounts.Created, PreviewCounts.Disposed + 1);
    }

    /// <summary>"A", "B", … "AA" for a 0-based column index, as Excel names columns.</summary>
    internal static string ColumnLetter(int index)
    {
        string letters = "";
        for (int n = index + 1; n > 0; n = (n - 1) / 26)
        {
            letters = (char)('A' + (n - 1) % 26) + letters;
        }

        return letters;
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
