namespace AutoSheetGenerator.Models;

/// <summary>
/// What Start will do (F5–F7): one job per ticked row that can run (create, or update an existing sheet),
/// and the Project Information values to write once, if the user chose to. Built only from validated rows,
/// so blocked rows never get in.
/// </summary>
public sealed record SheetPlan(IReadOnlyList<SheetJob> Jobs, IReadOnlyDictionary<string, string>? ProjectInformation)
{
    public static SheetPlan From(IEnumerable<ValidatedRow> tickedRows, IReadOnlyDictionary<string, string>? projectInformation) =>
        new(tickedRows.Where(r => r.CanRun).Select(r => new SheetJob(
                r.Request.RowNumber,
                r.Request.Number,
                r.Request.Name,
                r.ExistingSheet?.Id,
                r.TitleBlock?.Id ?? 0,
                // An empty cell leaves the parameter as it is; it never clears it.
                r.Request.Parameters.Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => p.Value.Trim()),
                r.ViewsToPlace.Select(v => v.Id).ToList()))
            .ToList(),
            projectInformation);

    /// <summary>The Run setting "Automatic" (the user's choice for the default, 2026-11-15).</summary>
    public const int Automatic = -1;

    /// <summary>From this many views to place, Automatic runs in groups (placing a view costs about 1.7 s in Revit, S5-1).</summary>
    public const int AutomaticGroupFromViews = 15;

    public const int GroupSize = 10;

    /// <summary>
    /// The group size to run with: Automatic is all at once (one Undo) when the plan places fewer than
    /// <see cref="AutomaticGroupFromViews"/> views, else groups of <see cref="GroupSize"/> (progress and Cancel).
    /// </summary>
    public int ChunkSizeFor(int setting) =>
        setting != Automatic ? setting : Jobs.Sum(j => j.ViewIds.Count) < AutomaticGroupFromViews ? 0 : GroupSize;

    /// <summary>The jobs in groups of <paramref name="size"/> (all in one group when size is 0 or more than the count).</summary>
    public IReadOnlyList<IReadOnlyList<SheetJob>> Chunks(int size) =>
        size <= 0 || size >= Jobs.Count
            ? new[] { Jobs }
            : Jobs.Chunk(size).Select(c => (IReadOnlyList<SheetJob>)c).ToList();
}

/// <summary>One sheet to make or update: the row it came from, its values, its title block and the views to place.</summary>
public sealed record SheetJob(
    int RowNumber,
    string Number,
    string Name,
    long? ExistingSheetId,
    long TitleBlockId,
    IReadOnlyDictionary<string, string> Parameters,
    IReadOnlyList<long> ViewIds)
{
    public bool IsUpdate => ExistingSheetId is not null;

    public string Label => $"Row {RowNumber} ({Number})";
}

/// <summary>What a run (or one chunk of it) did; chunks add up with <see cref="Plus"/>.</summary>
public sealed record BatchResult(
    int Created,
    int Updated,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> Warnings,
    int ProjectValuesWritten,
    long DurationMs)
{
    public static BatchResult Empty { get; } = new(0, 0, Array.Empty<string>(), Array.Empty<string>(), 0, 0);

    /// <summary>How many views were placed on the sheets (F8).</summary>
    public int ViewsPlaced { get; init; }

    /// <summary>Where the time went, for the log ("regenerate 900 ms, viewports 17000 ms, commit 300 ms").</summary>
    public string Detail { get; init; } = "";

    public BatchResult Plus(BatchResult other) => new(Created + other.Created, Updated + other.Updated,
        Failures.Concat(other.Failures).ToList(), Warnings.Concat(other.Warnings).ToList(),
        ProjectValuesWritten + other.ProjectValuesWritten, DurationMs + other.DurationMs) { ViewsPlaced = ViewsPlaced + other.ViewsPlaced };

    /// <summary>"105 created, 2 updated, 20 views placed, 1 failed (see the log)".</summary>
    public string Summary =>
        $"{Created} created, {Updated} updated" +
        (ViewsPlaced > 0 ? $", {ViewsPlaced} view(s) placed" : "") +
        (Failures.Count > 0 ? $", {Failures.Count} failed (see the log)" : "") +
        (Warnings.Count > 0 ? $", {Warnings.Count} warning(s)" : "") +
        (ProjectValuesWritten > 0 ? $"; Project Information: {ProjectValuesWritten} value(s)" : "");
}
