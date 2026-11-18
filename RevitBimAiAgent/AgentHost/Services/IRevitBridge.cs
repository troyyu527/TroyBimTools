using System.Text.Json;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>Runs a Revit tool in the add-in and returns its JSON result. Faked in tests and evals.</summary>
public interface IRevitBridge
{
    /// <exception cref="RevitUnavailableException">Revit (with the add-in) isn't reachable, or didn't answer in time.</exception>
    /// <exception cref="RevitToolException">The add-in ran the tool and reported an error.</exception>
    Task<JsonElement> CallAsync(string tool, JsonElement? arguments, CancellationToken cancellationToken);
}

/// <summary>Revit isn't reachable; the message says why, for the user.</summary>
public sealed class RevitUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The add-in reported an error for a tool call; the message is the add-in's, for the user.</summary>
public sealed class RevitToolException(string message) : Exception(message);
