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
    /// <summary>
    /// Revit's live view of an existing sheet (F11, <c>PreviewControl</c>) for the window to host; the caller
    /// disposes it when the row changes. Created on Revit's thread, inside an API call.
    /// </summary>
    Task<System.Windows.FrameworkElement> CreateSheetPreviewAsync(long sheetId);

    /// <summary>Exports the sheets to PDF and/or DWG in the folder (F10); refused in Viewer mode.</summary>
    Task<ExportResult> ExportAsync(string folder, IReadOnlyList<ExportItem> items, ExportOptions options);

    Task<BatchResult> RunBatchAsync(IReadOnlyList<SheetJob> jobs, IReadOnlyDictionary<string, string>? projectInformation, string undoName);
}
