using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// The add-in's end of the pipe: serves "TroyBimTools.RevitBimAiAgent.&lt;Revit pid&gt;" to this user only,
/// runs the tool calls of every connected host (the pane's, or one started by an MCP client), and sends the
/// pane's chat to the pane's host. No Revit API here: tools run through <see cref="RevitToolExecutor"/>.
/// </summary>
public sealed class AgentPipeServer : IDisposable
{
    private readonly Func<string, JsonElement?, Task<JsonElement>> _runTool;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<string>> _chats = new();
    private Connection? _pane;
    private TaskCompletionSource<Connection> _paneConnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _nextChat;

    /// <param name="pipeName">From <see cref="ProtocolInfo.PipeName"/>.</param>
    /// <param name="runTool">Runs a tool (on Revit's thread) and returns its JSON result; an exception's message goes back as the error.</param>
    /// <param name="log">The add-in's log.</param>
    public AgentPipeServer(string pipeName, Func<string, JsonElement?, Task<JsonElement>> runTool, Action<string> log)
    {
        PipeName = pipeName;
        _runTool = runTool;
        _log = log;
    }

    public string PipeName { get; }

    /// <summary>Raised (on a pipe thread) when the pane's host connects (true) or its connection closes (false).</summary>
    public event Action<bool>? PaneConnectionChanged;

    /// <summary>Starts accepting hosts in the background.</summary>
    public void Start() => _ = Task.Run(AcceptLoopAsync);

    /// <summary>Sends the user's text to the pane's host and waits for the agent's answer.</summary>
    /// <param name="connectTimeout">How long to wait for the pane's host to connect (it may be starting).</param>
    public async Task<string> AskAsync(string text, TimeSpan connectTimeout, CancellationToken cancellationToken)
    {
        Connection pane;
        try
        {
            pane = await _paneConnected.Task.WaitAsync(connectTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("The agent isn't running. Click Restart.");
        }

        string id = Interlocked.Increment(ref _nextChat).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _chats[id] = answer;
        try
        {
            await pane.WriteAsync(new PipeMessage { Type = MessageTypes.Chat, Id = id, Body = PipeMessage.ToBody(text) }, cancellationToken).ConfigureAwait(false);
            return await answer.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _chats.TryRemove(id, out _);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _pane?.Stream.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            // CurrentUserOnly: only this Windows user's processes can connect
            var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                _log($"Pipe accept failed: {ex.Message}");
                await pipe.DisposeAsync().ConfigureAwait(false);
                await Task.Delay(1000).ConfigureAwait(false);
                continue;
            }

            _ = Task.Run(() => ServeAsync(new Connection(pipe)));
        }
    }

    private async Task ServeAsync(Connection connection)
    {
        string role = "?";
        try
        {
            PipeMessage? hello = await PipeFraming.ReadAsync(connection.Stream, _stop.Token).ConfigureAwait(false);
            if (hello?.Type != MessageTypes.Hello)
            {
                return;
            }

            Hello theirs = hello.BodyAs<Hello>();
            role = theirs.Role;
            await connection.WriteAsync(new PipeMessage { Type = MessageTypes.Hello, Body = PipeMessage.ToBody(new Hello(ProtocolInfo.Version, role)) }, _stop.Token).ConfigureAwait(false);
            if (theirs.Protocol != ProtocolInfo.Version)
            {
                _log($"Host refused: protocol {theirs.Protocol}, add-in {ProtocolInfo.Version}");
                return;
            }

            _log($"Host connected ({role})");
            if (role == HostRoles.Pane)
            {
                _pane = connection;
                _paneConnected.TrySetResult(connection);
                PaneConnectionChanged?.Invoke(true);
            }

            while (await PipeFraming.ReadAsync(connection.Stream, _stop.Token).ConfigureAwait(false) is { } message)
            {
                if (message.Type == MessageTypes.ToolCall)
                {
                    _ = RunToolAsync(connection, message);
                }
                else if (message.Type == MessageTypes.ChatReply && _chats.TryGetValue(message.Id, out TaskCompletionSource<string>? waiting))
                {
                    if (message.Error is not null)
                    {
                        waiting.TrySetException(new InvalidOperationException(message.Error));
                    }
                    else
                    {
                        waiting.TrySetResult(message.BodyAs<string>());
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or InvalidDataException or JsonException)
        {
            if (!_stop.IsCancellationRequested)
            {
                _log($"Host connection ({role}) closed: {ex.Message}");
            }
        }
        finally
        {
            await connection.Stream.DisposeAsync().ConfigureAwait(false);
            if (ReferenceEquals(_pane, connection))
            {
                _pane = null;
                _paneConnected = new TaskCompletionSource<Connection>(TaskCreationOptions.RunContinuationsAsynchronously);
                foreach (TaskCompletionSource<string> waiting in _chats.Values)
                {
                    waiting.TrySetException(new InvalidOperationException("The agent stopped before it answered."));
                }

                PaneConnectionChanged?.Invoke(false);
            }

            _log($"Host disconnected ({role})");
        }
    }

    private async Task RunToolAsync(Connection connection, PipeMessage call)
    {
        PipeMessage reply;
        try
        {
            JsonElement result = await _runTool(call.Name ?? "", call.Body).ConfigureAwait(false);
            reply = new PipeMessage { Type = MessageTypes.ToolResult, Id = call.Id, Body = result };
        }
        catch (Exception ex)
        {
            reply = new PipeMessage { Type = MessageTypes.ToolResult, Id = call.Id, Error = ex.Message };
        }

        try
        {
            await connection.WriteAsync(reply, _stop.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            _log($"Tool result not sent: {ex.Message}");
        }
    }

    /// <summary>One connected host: its stream and a lock so replies from several tasks never interleave.</summary>
    private sealed class Connection(Stream stream)
    {
        private readonly SemaphoreSlim _writeGate = new(1, 1);

        public Stream Stream { get; } = stream;

        public async Task WriteAsync(PipeMessage message, CancellationToken cancellationToken)
        {
            await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await PipeFraming.WriteAsync(Stream, message, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _writeGate.Release();
            }
        }
    }
}
