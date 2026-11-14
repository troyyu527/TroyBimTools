using System.IO;
using System.Text.Json;
using ModelHealthChecker.Models;

namespace ModelHealthChecker.Services;

/// <summary>The scan history per model, as the pane uses it.</summary>
public interface IHistoryStore
{
    void Append(string modelTitle, HistoryLine line);

    IReadOnlyList<HistoryLine> Read(string modelTitle);
}

/// <summary>
/// Keeps one history file per model (JSON lines) in %LOCALAPPDATA%\TroyBimTools\ModelHealthChecker\history\:
/// each scan appends a line. A damaged line is skipped, never fatal.
/// </summary>
public sealed class HistoryStore : IHistoryStore
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly string _folder;

    public HistoryStore(string folder)
    {
        _folder = folder;
    }

    public static HistoryStore ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TroyBimTools", "ModelHealthChecker", "history"));

    public void Append(string modelTitle, HistoryLine line)
    {
        Directory.CreateDirectory(_folder);
        File.AppendAllText(PathFor(modelTitle), JsonSerializer.Serialize(line, Json) + Environment.NewLine);
    }

    public IReadOnlyList<HistoryLine> Read(string modelTitle)
    {
        string path = PathFor(modelTitle);
        if (!File.Exists(path))
        {
            return Array.Empty<HistoryLine>();
        }

        var lines = new List<HistoryLine>();
        foreach (string text in File.ReadLines(path).Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            try
            {
                if (JsonSerializer.Deserialize<HistoryLine>(text, Json) is { } line)
                {
                    lines.Add(line);
                }
            }
            catch (JsonException)
            {
                // A line cut off by a crash: skip it.
            }
        }

        return lines;
    }

    /// <summary>The file for a model: its title with characters Windows forbids removed.</summary>
    internal string PathFor(string modelTitle) =>
        Path.Combine(_folder, string.Concat(modelTitle.Split(Path.GetInvalidFileNameChars())) + ".jsonl");
}
