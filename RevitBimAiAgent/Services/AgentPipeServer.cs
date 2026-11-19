using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// The add-in's end of the pipe: serves "TroyBimTools.RevitBimAiAgent.&lt;Revit pid&gt;" to this user only,
/// runs the tool calls of every connected host (the pane's, or one started by an MCP client), and sends the
/// pane's chat, Stop and model picker to the pane's host. No Revit API here: tools run through <see cref="RevitToolExecutor"/>.
/// </summary>
public sealed class AgentPipeServer : IDisposable
{
    private readonly Func<string, JsonElement?, Task<JsonElement>> _runTool;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, Waiting> _waiting = new();
    private Connection? _pane;
    private TaskCompletionSource<Connection> _paneConnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _nextId;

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

    /// <summary>
    /// Sends the user's turn to the pane's host; <paramref name="onStep"/> gets the agent's steps as they happen (on a
    /// pipe thread). Returns the final answer or question. Cancelling sends Stop: the host ends the turn with "Stopped.".
    /// </summary>
    /// <param name="connectTimeout">How long to wait for the pane's host to connect (it may be starting).</param>
    public async Task<AgentEvent> AskAsync(ChatTurn turn, Action<AgentEvent> onStep, TimeSpan connectTimeout, CancellationToken cancellationToken)
    {
        Connection pane = await PaneAsync(connectTimeout, cancellationToken).ConfigureAwait(false);
        string id = NextId();
        var waiting = new Waiting(onStep);
        _waiting[id] = waiting;
        try
        {
            await pane.WriteAsync(new PipeMessage { Type = MessageTypes.Chat, Id = id, Body = PipeMessage.ToBody(turn) }, cancellationToken).ConfigureAwait(false);
            // Stop: the host cancels the turn and answers "Stopped." (or the pane gives up after a few seconds)
            using CancellationTokenRegistration stop = cancellationToken.Register(() =>
            {
                _ = pane.WriteAsync(new PipeMessage { Type = MessageTypes.ChatCancel, Id = id }, CancellationToken.None);
                _ = Task.Delay(StopGrace).ContinueWith(_ => waiting.Reply.TrySetException(new InvalidOperationException("Stopped.")), TaskScheduler.Default);
            });
            PipeMessage reply = await waiting.Reply.Task.ConfigureAwait(false);
            return reply.Error is not null ? throw new InvalidOperationException(reply.Error) : reply.BodyAs<AgentEvent>();
        }
        finally
        {
            _waiting.TryRemove(id, out _);
        }
    }

    /// <summary>The installed models and the current one; with <paramref name="select"/>, switches the agent to that model.</summary>
    public async Task<ModelList> ModelsAsync(string? select, TimeSpan connectTimeout, CancellationToken cancellationToken)
    {
        Connection pane = await PaneAsync(connectTimeout, cancellationToken).ConfigureAwait(false);
        string id = NextId();
        var waiting = new Waiting(_ => { });
        _waiting[id] = waiting;
        try
        {
            await pane.WriteAsync(new PipeMessage { Type = MessageTypes.Models, Id = id, Body = select is null ? null : PipeMessage.ToBody(select) }, cancellationToken).ConfigureAwait(false);
            PipeMessage reply = await waiting.Reply.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
            return reply.Error is not null ? throw new InvalidOperationException(reply.Error) : reply.BodyAs<ModelList>();
        }
        finally
        {
            _waiting.TryRemove(id, out _);
        }
    }

    /// <summary>After Stop, how long the pane waits for the host to confirm before it stops waiting anyway.</summary>
    public static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(5);

    private async Task<Connection> PaneAsync(TimeSpan connectTimeout, CancellationToken cancellationToken)
    {
        try
        {
            return await _paneConnected.Task.WaitAsync(connectTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("The agent isn't running. Click Restart.");
        }
    }

    private string NextId() => Interlocked.Increment(ref _nextId).ToString(System.Globalization.CultureInfo.InvariantCulture);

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
                else if (message.Type == MessageTypes.ChatEvent && _waiting.TryGetValue(message.Id, out Waiting? chat))
                {
                    chat.OnStep(message.BodyAs<AgentEvent>());
                }
                else if (message.Type is MessageTypes.ChatReply or MessageTypes.ModelsReply && _waiting.TryGetValue(message.Id, out Waiting? waiting))
                {
                    waiting.Reply.TrySetResult(message);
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
                foreach (Waiting waiting in _waiting.Values)
                {
                    waiting.Reply.TrySetException(new InvalidOperationException("The agent stopped before it answered."));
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

    /// <summary>A request waiting for the pane's host: its reply, and (chat) where its steps go.</summary>
    private sealed class Waiting(Action<AgentEvent> onStep)
    {
        public Action<AgentEvent> OnStep { get; } = onStep;

        public TaskCompletionSource<PipeMessage> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
