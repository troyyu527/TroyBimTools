using System.Text.Json;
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
            _ => throw new InvalidOperationException($"Unknown tool \"{tool}\"."),
        };
        return PipeMessage.ToBody(result);
    }

    private async Task<T> InRevit<T>(Func<Autodesk.Revit.UI.UIApplication, T> work)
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
