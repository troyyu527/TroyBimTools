using System.Text.Json;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>One line of the trace: when, which conversation and turn, and the agent's step.</summary>
public sealed record TraceEntry(DateTimeOffset Time, string ConversationId, int Turn, AgentEvent Event);

/// <summary>
/// The agent's steps as JSON lines, one file per host session in
/// %LOCALAPPDATA%\TroyBimTools\RevitBimAiAgent\traces\ (the pane shows the same steps). For debugging, the demo
/// and eval data. Text deltas are left out: the answer that follows holds them all.
/// </summary>
public sealed class TraceLog
{
    private readonly object _gate = new();

    public TraceLog(string filePath)
    {
        FilePath = filePath;
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
    }

    public string FilePath { get; }

    public static TraceLog ForThisProcess() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TroyBimTools", "RevitBimAiAgent", "traces",
        $"trace-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.jsonl"));

    public void Write(string conversationId, int turn, AgentEvent agentEvent)
    {
        if (agentEvent.Kind == AgentEventKinds.Delta)
        {
            return;
        }

        string line = JsonSerializer.Serialize(new TraceEntry(DateTimeOffset.Now, conversationId, turn, agentEvent), PipeMessage.Json);
        lock (_gate)
        {
            File.AppendAllText(FilePath, line + Environment.NewLine);
        }
    }

    public static List<TraceEntry> Read(string filePath) =>
        File.ReadLines(filePath)
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<TraceEntry>(line, PipeMessage.Json)!)
            .ToList();
}
