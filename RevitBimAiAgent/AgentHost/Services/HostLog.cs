namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>
/// The host's log file, next to the add-in's: %LOCALAPPDATA%\TroyBimTools\RevitBimAiAgent\logs\AgentHost-*.log.
/// Never the console: in stdio mode standard output carries the MCP protocol.
/// </summary>
public sealed class HostLog
{
    private readonly object _gate = new();

    public HostLog(string filePath)
    {
        FilePath = filePath;
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
    }

    public string FilePath { get; }

    /// <summary>A new log for this host process, in the standard folder.</summary>
    public static HostLog ForThisProcess(string mode) => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TroyBimTools", "RevitBimAiAgent", "logs",
        $"AgentHost-{DateTime.Now:yyyyMMdd-HHmmss}-{mode}-{Environment.ProcessId}.log"));

    public void Info(string message) => Write("INFO", message);

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    private void Write(string level, string message)
    {
        lock (_gate)
        {
            File.AppendAllText(FilePath, $"{DateTime.Now:HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
        }
    }
}
