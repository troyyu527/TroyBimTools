using System.Text.RegularExpressions;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>
/// The scope the user's words name: "the selected doors", "these stairs" → selection; "the whole model" → model; else
/// none (the tool's default, the active view). Code decides it, not the model: qwen3:8b passed "view" for "the selected
/// stairs" in Revit (Step 7). Pure.
/// </summary>
public static partial class ScopeHint
{
    public static string? From(string request) =>
        Selection().IsMatch(request) ? "selection"
        : Model().IsMatch(request) ? "model"
        : null;

    [GeneratedRegex(@"\b(selected|selection|these)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Selection();

    [GeneratedRegex(@"\b(whole|entire) (model|building|project)\b|\bon all levels\b|\bin the model\b", RegexOptions.IgnoreCase)]
    private static partial Regex Model();
}
