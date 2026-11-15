using AutoSheetGenerator.Models;

namespace AutoSheetGenerator.Services;

/// <summary>
/// What the window asks of Revit. Every call runs on Revit's thread through the ExternalEvent queue, so the
/// window stays modeless; tests and the UI preview use a fake.
/// </summary>
public interface IRevitGateway
{
    /// <summary>Title blocks, sheets, views and Project Information of the active document.</summary>
    Task<ProjectSnapshot> ReadProjectAsync();

    /// <summary>
    /// Creates or updates the jobs (and writes the Project Information values, if given) as one undo step;
    /// the only call that changes the model.
    /// </summary>
    Task<BatchResult> RunBatchAsync(IReadOnlyList<SheetJob> jobs, IReadOnlyDictionary<string, string>? projectInformation, string undoName);
}
