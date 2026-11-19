using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>
/// The short context block sent with every request (Step 3 adds it to the agent's prompt), so the model knows
/// what is open without a tool call. Pure: built from <see cref="RevitContext"/>.
/// </summary>
public static class ContextBuilder
{
    public static string Build(RevitContext context)
    {
        if (context.DocumentTitle is null)
        {
            return "Revit has no model open.";
        }

        string level = context.LevelName is null ? "" : $", level \"{context.LevelName}\"";
        string selection = context.SelectionCount switch
        {
            0 => "Nothing is selected.",
            1 => "1 element is selected.",
            int n => $"{n} elements are selected.",
        };
        return $"Open model: \"{context.DocumentTitle}\". Active view: \"{context.ViewName}\" ({context.ViewType}{level}). {selection}";
    }
}
