namespace RevitBimAiAgent.Protocol;

/// <summary>The kinds of <see cref="PipeMessage"/>, the pipe's names for its tools, and the hello details.</summary>
public static class MessageTypes
{
    /// <summary>Host → add-in first, then the add-in's answer; Body is a <see cref="Hello"/>.</summary>
    public const string Hello = "hello";

    /// <summary>Host → add-in: run a Revit tool (Name), Body = its arguments.</summary>
    public const string ToolCall = "tool_call";

    /// <summary>Add-in → host: the tool's result (Body) or Error.</summary>
    public const string ToolResult = "tool_result";

    /// <summary>Add-in → host (the pane's host only): the user's text, Body = a string.</summary>
    public const string Chat = "chat";

    /// <summary>Host → add-in: the agent's answer to a chat (Body = a string) or Error.</summary>
    public const string ChatReply = "chat_reply";
}

/// <summary>The roles a host connects in: the pane's own host, or one started by an outside MCP client.</summary>
public static class HostRoles
{
    public const string Pane = "pane";
    public const string Mcp = "mcp";
}

/// <summary>The Revit tools the add-in runs for the host.</summary>
public static class ToolNames
{
    public const string GetRevitContext = "get_revit_context";
}

/// <summary>The hello both sides send: protocol version, and the host's role.</summary>
public sealed record Hello(int Protocol, string Role);
