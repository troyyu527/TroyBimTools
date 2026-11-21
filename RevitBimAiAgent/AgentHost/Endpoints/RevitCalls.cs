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

/// <summary>JSON for tool and resource results.</summary>
internal static class McpJson
{
    /// <summary>
    /// Results as plain JSON text: quotes in names stay quotes. The default encoder writes 36" as 36", which
    /// a small model copied into its answers (Step 3 probe). The text goes to models and MCP clients, never HTML.
    /// </summary>
    public static readonly JsonSerializerOptions Results = new(McpJsonUtilities.DefaultOptions)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

/// <summary>Everything our MCP server offers, bound to one bridge (and the code index), for any transport (in-process, HTTP, stdio).</summary>
public static class RevitMcp
{
    public static IReadOnlyList<McpServerTool> Tools(IRevitBridge revit, CodeLibrary? code = null) =>
    [
        .. Bind<McpServerToolAttribute, McpServerTool>(new RevitReadTools(revit), Create),
        .. Bind<McpServerToolAttribute, McpServerTool>(new RevitViewTools(revit), Create),
        .. Bind<McpServerToolAttribute, McpServerTool>(new RevitChangeTools(revit), Create),
        .. Bind<McpServerToolAttribute, McpServerTool>(new CheckTools(revit, new CheckMemory()), Create),
        .. code is null ? [] : Bind<McpServerToolAttribute, McpServerTool>(new CodeTools(code), Create),
    ];

    public static IReadOnlyList<McpServerResource> Resources(IRevitBridge revit, CodeLibrary? code = null) =>
    [
        .. Bind<McpServerResourceAttribute, McpServerResource>(new RevitResources(revit), (m, t) => McpServerResource.Create(m, t)),
        .. code is null ? [] : Bind<McpServerResourceAttribute, McpServerResource>(new CodeResources(code), (m, t) => McpServerResource.Create(m, t)),
    ];

    public static IReadOnlyList<McpServerPrompt> Prompts() =>
        new[] { typeof(CodePrompts), typeof(CheckPrompts) }.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method => method.GetCustomAttribute<McpServerPromptAttribute>() is not null)
            .Select(method => McpServerPrompt.Create(method))
            .ToList();

    private static McpServerTool Create(MethodInfo method, object target) =>
        McpServerTool.Create(method, target, new McpServerToolCreateOptions { SerializerOptions = McpJson.Results });

    private static List<TItem> Bind<TAttribute, TItem>(object target, Func<MethodInfo, object, TItem> create)
        where TAttribute : Attribute =>
        target.GetType().GetMethods()
            .Where(method => method.GetCustomAttribute<TAttribute>() is not null)
            .Select(method => create(method, target))
            .ToList();
}
