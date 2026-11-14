using System.IO;

namespace TroyBimTools.Common;

/// <summary>
/// One plain-text log file per Revit session and add-in, in %LOCALAPPDATA%\TroyBimTools\&lt;Project&gt;\logs\.
/// Inside Revit, Console output goes nowhere, so this is where add-ins report what happened.
/// </summary>
public sealed class FileLog
{
    private readonly object _gate = new();
    private readonly Func<DateTime> _clock;

    public FileLog(string folder, string project, Func<DateTime> clock)
    {
        _clock = clock;
        Directory.CreateDirectory(folder);
        FilePath = Path.Combine(folder, FileNameFor(project, clock()));
    }

    public string FilePath { get; }

    /// <summary>The log for one add-in in this session, in the standard folder.</summary>
    public static FileLog ForProject(string project)
    {
        string folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            BrandInfo.AppDataFolderName, project, "logs");
        return new FileLog(folder, project, () => DateTime.Now);
    }

    public void Info(string message) => Write("INFO", message);

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    internal static string FileNameFor(string project, DateTime start) => $"{project}-{start:yyyyMMdd-HHmmss}.log";

    private void Write(string level, string message)
    {
        string line = $"{_clock():yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}";
        lock (_gate)
        {
            File.AppendAllText(FilePath, line);
        }
    }
}
