using AutoSheetGenerator.Models;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace AutoSheetGenerator.Services;

/// <summary>Revit implementation of the window's calls, run through Common's RevitRequestHandler.</summary>
public sealed class RevitGateway : IRevitGateway
{
    private readonly RevitRequestHandler _requests;
    private readonly RevitProjectReader _reader;
    private readonly RevitSheetWriter _writer;

    public RevitGateway(RevitRequestHandler requests, RevitProjectReader reader, RevitSheetWriter writer)
    {
        _requests = requests;
        _reader = reader;
        _writer = writer;
    }

    public Task<ProjectSnapshot> ReadProjectAsync() => _requests.Enqueue(app => _reader.Read(ActiveDocument(app)));

    public Task<BatchResult> RunBatchAsync(IReadOnlyList<SheetJob> jobs, IReadOnlyDictionary<string, string>? projectInformation, string undoName) =>
        _requests.Enqueue(app => _writer.Run(ActiveDocument(app), jobs, projectInformation, undoName));

    public Task<System.Windows.FrameworkElement> CreateSheetPreviewAsync(long sheetId) =>
        _requests.Enqueue<System.Windows.FrameworkElement>(app => new PreviewControl(ActiveDocument(app), new ElementId(sheetId)));

    private readonly RevitExporter _exporter = new();

    public Task<ExportResult> ExportAsync(string folder, IReadOnlyList<ExportItem> items, ExportOptions options) =>
        _requests.Enqueue(app => _exporter.Export(ActiveDocument(app), folder, items, options));

    private static Document ActiveDocument(UIApplication app) =>
        app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("Open a model first.");
}
