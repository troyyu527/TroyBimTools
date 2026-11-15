using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ParameterSyncPro.Models;
using TroyBimTools.Common;

namespace ParameterSyncPro.Services;

/// <summary>Revit implementation of the window's calls, run through Common's RevitRequestHandler.</summary>
public sealed class RevitGateway : IRevitGateway
{
    private readonly RevitRequestHandler _requests;
    private readonly RevitModelReader _reader;

    private readonly RevitParameterWriter _writer;

    public RevitGateway(RevitRequestHandler requests, RevitModelReader reader, RevitParameterWriter writer)
    {
        _requests = requests;
        _reader = reader;
        _writer = writer;
    }

    public Task<SyncResult> ApplyAsync(SyncPlan plan) =>
        _requests.Enqueue(app => _writer.Apply(ActiveDocument(app), plan));

    public Task<IReadOnlyList<CategoryInfo>> GetCategoriesAsync() =>
        _requests.Enqueue(app => _reader.ReadCategories(ActiveDocument(app)));

    public Task<IReadOnlyList<ParameterInfo>> GetParametersAsync(string builtInCategory) =>
        _requests.Enqueue(app => _reader.ReadParameters(ActiveDocument(app), Enum.Parse<BuiltInCategory>(builtInCategory)));

    public Task<CategorySheet> ReadSheetAsync(CategoryInfo category, IReadOnlyList<ParameterInfo> parameters) =>
        _requests.Enqueue(app => _reader.ReadSheet(ActiveDocument(app), category, parameters));

    public Task<ModelSide> ReadModelSideAsync(IReadOnlyCollection<string> uniqueIds, IReadOnlyList<(string Key, bool IsType)> columns) =>
        _requests.Enqueue(app => _reader.ReadModelSide(ActiveDocument(app), uniqueIds, columns));

    private static Document ActiveDocument(UIApplication app) =>
        app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("Open a model first.");
}
