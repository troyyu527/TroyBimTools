using System.Reflection;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RevitBimAiAgent.AgentHost.Services;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Endpoints;

/// <summary>Forwards an MCP call to the add-in; errors meant for the user (Revit closed or busy, the add-in refused) become the call's error text.</summary>
internal sealed class RevitCalls(IRevitBridge revit)
{
    public async Task<T> Call<T>(string tool, object? arguments, CancellationToken cancellationToken)
    {
        JsonElement json = await Raw(tool, arguments, cancellationToken).ConfigureAwait(false);
        return json.Deserialize<T>(PipeMessage.Json) ?? throw new McpException($"Revit returned no {typeof(T).Name}.");
    }

    public async Task<string> Json(string tool, CancellationToken cancellationToken) =>
        (await Raw(tool, null, cancellationToken).ConfigureAwait(false)).GetRawText();

    private async Task<JsonElement> Raw(string tool, object? arguments, CancellationToken cancellationToken)
    {
        try
        {
            return await revit.CallAsync(tool, arguments is null ? null : PipeMessage.ToBody(arguments), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is RevitUnavailableException or RevitToolException)
        {
            throw new McpException(ex.Message, ex);
        }
    }
}

/// <summary>Everything our MCP server offers, bound to one bridge, for any transport (in-process, HTTP, stdio).</summary>
public static class RevitMcp
{
    /// <summary>
    /// Results as plain JSON text: quotes in names stay quotes. The default encoder writes 36" as 36", which
    /// a small model copied into its answers (Step 3 probe). The text goes to models and MCP clients, never HTML.
    /// </summary>
    private static readonly JsonSerializerOptions ResultJson = new(McpJsonUtilities.DefaultOptions)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static IReadOnlyList<McpServerTool> Tools(IRevitBridge revit) =>
    [
        .. Bind<McpServerToolAttribute, McpServerTool>(new RevitReadTools(revit), Create),
        .. Bind<McpServerToolAttribute, McpServerTool>(new RevitViewTools(revit), Create),
        .. Bind<McpServerToolAttribute, McpServerTool>(new RevitChangeTools(revit), Create),
    ];

    public static IReadOnlyList<McpServerResource> Resources(IRevitBridge revit) =>
        Bind<McpServerResourceAttribute, McpServerResource>(new RevitResources(revit), (m, t) => McpServerResource.Create(m, t));

    private static McpServerTool Create(MethodInfo method, object target) =>
        McpServerTool.Create(method, target, new McpServerToolCreateOptions { SerializerOptions = ResultJson });

    private static List<TItem> Bind<TAttribute, TItem>(object target, Func<MethodInfo, object, TItem> create)
        where TAttribute : Attribute =>
        target.GetType().GetMethods()
            .Where(method => method.GetCustomAttribute<TAttribute>() is not null)
            .Select(method => create(method, target))
            .ToList();
}
