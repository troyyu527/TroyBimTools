using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Protocol;
using TroyBimTools.Common;

namespace RevitBimAiAgent.Services;

/// <summary>Runs the host's tool calls on Revit's thread (through the ExternalEvent queue) and returns their JSON.</summary>
public sealed class RevitToolExecutor(RevitRequestHandler requests)
{
    /// <summary>A request Revit hasn't started by then fails (a modal dialog or another command holds Revit).</summary>
    public static readonly TimeSpan RevitTimeout = TimeSpan.FromSeconds(10);

    public async Task<JsonElement> RunAsync(string tool, JsonElement? arguments)
    {
        object result = tool switch
        {
            ToolNames.GetRevitContext => await InRevit(ModelQuery.ReadContext).ConfigureAwait(false),
            ToolNames.FindElements => await WithArgs<FindElementsArgs, RowPage<ElementRow>>(arguments, (app, a) => ModelQuery.FindElements(Doc(app), a)).ConfigureAwait(false),
            ToolNames.GetParameters => await WithArgs<GetParametersArgs, IReadOnlyList<ElementParameters>>(arguments, (app, a) => ModelQuery.GetParameters(Doc(app), a)).ConfigureAwait(false),
            ToolNames.ListLevels => await InRevit(app => ModelQuery.ListLevels(Doc(app))).ConfigureAwait(false),
            ToolNames.ListGrids => await InRevit(app => ModelQuery.ListGrids(Doc(app))).ConfigureAwait(false),
            ToolNames.ListTypes => await WithArgs<CategoryArgs, RowPage<TypeInfo>>(arguments, (app, a) => ModelQuery.ListTypes(Doc(app), a)).ConfigureAwait(false),
            ToolNames.ListViews => await InRevit(app => ModelQuery.ListViews(Doc(app), Args(arguments, new ListViewsArgs()))).ConfigureAwait(false),
            ToolNames.GetSelection => await InRevit(app => ModelQuery.GetSelection(UiDoc(app))).ConfigureAwait(false),
            ToolNames.GetModelSummary => await InRevit(app => ModelQuery.Summary(Doc(app))).ConfigureAwait(false),
            ToolNames.SelectElements => await WithArgs<ElementIdsArgs, ViewActionResult>(arguments, (app, a) => ViewActions.Select(UiDoc(app), a.Ids)).ConfigureAwait(false),
            ToolNames.ZoomTo => await WithArgs<ElementIdsArgs, ViewActionResult>(arguments, (app, a) => ViewActions.ZoomTo(UiDoc(app), a.Ids)).ConfigureAwait(false),
            ToolNames.IsolateTemporary => await WithArgs<ElementIdsArgs, ViewActionResult>(arguments, (app, a) => ViewActions.Isolate(UiDoc(app), a.Ids)).ConfigureAwait(false),
            ToolNames.ResetIsolation => await InRevit(app => ViewActions.ResetIsolation(UiDoc(app))).ConfigureAwait(false),
            _ => throw new InvalidOperationException($"Unknown tool \"{tool}\"."),
        };
        return PipeMessage.ToBody(result);
    }

    private static UIDocument UiDoc(UIApplication app) =>
        app.ActiveUIDocument ?? throw new InvalidOperationException("No model is open in Revit.");

    private static Document Doc(UIApplication app) => UiDoc(app).Document;

    /// <summary>The tool's arguments (read before going to Revit's thread, so bad JSON never reaches Revit).</summary>
    private static T Args<T>(JsonElement? arguments, T? fallback = null)
        where T : class
    {
        try
        {
            if (arguments is { ValueKind: JsonValueKind.Object } json && json.Deserialize<T>(PipeMessage.Json) is { } value)
            {
                return value;
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"The tool's arguments are not valid: {ex.Message}");
        }

        return fallback ?? throw new InvalidOperationException("The tool's arguments are missing.");
    }

    private Task<TResult> WithArgs<TArgs, TResult>(JsonElement? arguments, Func<UIApplication, TArgs, TResult> work)
        where TArgs : class
    {
        TArgs args = Args<TArgs>(arguments);
        return InRevit(app => work(app, args));
    }

    private async Task<T> InRevit<T>(Func<UIApplication, T> work)
    {
        try
        {
            return await requests.Enqueue(work).WaitAsync(RevitTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(
                $"Revit didn't run the request within {RevitTimeout.TotalSeconds:0} s. Close any open dialog or finish the current command, then try again.");
        }
    }
}
