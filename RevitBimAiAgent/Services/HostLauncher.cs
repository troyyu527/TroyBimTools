using System.Diagnostics;
using System.IO;

namespace RevitBimAiAgent.Services;

/// <summary>
/// Starts the pane's Agent Host (AgentHost\RevitBimAiAgent.AgentHost.exe --pane &lt;pipe&gt;) and restarts it once
/// if it stops while Revit runs. The host exits by itself when Revit closes the pipe.
/// </summary>
public sealed class HostLauncher : IDisposable
{
    private readonly string _hostPath;
    private readonly string _pipeName;
    private readonly Action<string> _log;
    private readonly object _gate = new();
    private Process? _process;
    private bool _restartedOnce;
    private bool _disposed;

    public HostLauncher(string hostPath, string pipeName, Action<string> log)
    {
        _hostPath = hostPath;
        _pipeName = pipeName;
        _log = log;
    }

    /// <summary>The host beside the add-in DLL.</summary>
    public static string DefaultHostPath =>
        Path.Combine(Path.GetDirectoryName(typeof(HostLauncher).Assembly.Location)!, "AgentHost", "RevitBimAiAgent.AgentHost.exe");

    /// <summary>A short status for the pane, raised on a background thread.</summary>
    public event Action<string>? StatusChanged;

    /// <summary>The running host's process id (for the in-Revit checks).</summary>
    public int? ProcessId
    {
        get
        {
            lock (_gate)
            {
                return _process is { HasExited: false } p ? p.Id : null;
            }
        }
    }

    /// <summary>Starts the host unless it is running.</summary>
    public void EnsureStarted()
    {
        lock (_gate)
        {
            if (_disposed || _process is { HasExited: false })
            {
                return;
            }

            Launch();
        }
    }

    /// <summary>The user's Restart: starts the host again and allows one more automatic restart.</summary>
    public void Restart()
    {
        lock (_gate)
        {
            _restartedOnce = false;
            if (_process is { HasExited: false } running)
            {
                return;
            }

            Launch();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
        }
    }

    private void Launch()
    {
        var start = new ProcessStartInfo(_hostPath, ["--pane", _pipeName])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(_hostPath)!,
        };
        Process process = Process.Start(start) ?? throw new InvalidOperationException("The Agent Host didn't start.");
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => OnExited(process);
        _process = process;
        _log($"Agent Host started (process {process.Id})");
    }

    private void OnExited(Process process)
    {
        string status;
        lock (_gate)
        {
            if (_disposed || !ReferenceEquals(process, _process))
            {
                return;
            }

            _log($"Agent Host stopped (exit code {process.ExitCode})");
            if (!_restartedOnce)
            {
                _restartedOnce = true;
                Launch();
                status = "Agent stopped — restarted";
            }
            else
            {
                status = "Agent stopped — click Restart";
            }
        }

        StatusChanged?.Invoke(status);
    }
}
