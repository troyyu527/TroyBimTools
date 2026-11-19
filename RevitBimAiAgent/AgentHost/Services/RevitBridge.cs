using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>
/// The host's end of the pipe to the add-in. Connects on first use (and again after Revit restarts), sends
/// tool calls and pairs the answers by id; in the pane's host it also answers the pane's chat messages.
/// </summary>
public sealed class RevitBridge : IRevitBridge, IAsyncDisposable
{
    /// <summary>A tool call Revit hasn't answered by then fails (Revit busy with a dialog or a command).</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(15);

    private const string NotRunning = "Revit with the BIM AI Agent add-in isn't running.";

    private readonly Func<CancellationToken, Task<Stream>> _connect;
    private readonly string _role;
    private readonly HostLog? _log;
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<PipeMessage>> _pending = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _chats = new();
    private readonly CancellationTokenSource _stopping = new();
    private Stream? _stream;
    private Task _disconnected = Task.CompletedTask;
    private int _nextId;

    /// <param name="connect">Opens the pipe (or a test stream); called again after a lost connection.</param>
    /// <param name="role">Sent in the hello: <see cref="HostRoles"/>.</param>
    public RevitBridge(Func<CancellationToken, Task<Stream>> connect, string role, HostLog? log = null)
    {
        _connect = connect;
        _role = role;
        _log = log;
    }

    /// <summary>The pane's host answers chat turns with this: the agent's steps, the last one ending the turn.</summary>
    public Func<ChatTurn, CancellationToken, IAsyncEnumerable<AgentEvent>>? ChatHandler { get; set; }

    /// <summary>The pane's model picker: list the models (null) or switch to one.</summary>
    public Func<string?, CancellationToken, Task<ModelList>>? ModelsHandler { get; set; }

    /// <summary>Completes when the current connection closes (Revit closed or the pipe broke).</summary>
    public Task Disconnected => _disconnected;

    /// <summary>A bridge to the add-in's pipe <paramref name="pipeName"/>.</summary>
    public static RevitBridge ForPipe(string pipeName, string role, HostLog? log) =>
        new(ct => OpenPipeAsync(pipeName, ct), role, log);

    /// <summary>A bridge to whichever Revit with the add-in is running (for hosts started by an MCP client).</summary>
    public static RevitBridge ForRunningRevit(string role, HostLog? log) =>
        new(ct => OpenPipeAsync(FindPipe(), ct), role, log);

    /// <summary>The add-in pipes open now (one per Revit with the add-in).</summary>
    public static string[] FindPipes() =>
        Directory.GetFiles(@"\\.\pipe\")
            .Select(Path.GetFileName)
            .Where(name => name!.StartsWith(ProtocolInfo.PipeNamePrefix, StringComparison.Ordinal))
            .ToArray()!;

    public async Task ConnectAsync(CancellationToken cancellationToken) => await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);

    public async Task<JsonElement> CallAsync(string tool, JsonElement? arguments, CancellationToken cancellationToken)
    {
        Stream stream = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        string id = Interlocked.Increment(ref _nextId).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var answer = new TaskCompletionSource<PipeMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = answer;
        try
        {
            await WriteAsync(stream, new PipeMessage { Type = MessageTypes.ToolCall, Id = id, Name = tool, Body = arguments }, cancellationToken).ConfigureAwait(false);
            PipeMessage reply = await answer.Task.WaitAsync(CallTimeout, cancellationToken).ConfigureAwait(false);
            if (reply.Error is not null)
            {
                throw new RevitToolException(reply.Error);
            }

            return reply.Body ?? JsonSerializer.SerializeToElement<object?>(null);
        }
        catch (TimeoutException)
        {
            throw new RevitUnavailableException(
                $"Revit didn't answer within {CallTimeout.TotalSeconds:0} s. It may be busy (a dialog or another command is open); try again when Revit is idle.");
        }
        catch (IOException ex)
        {
            throw new RevitUnavailableException("The connection to Revit was lost.", ex);
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stopping.Cancel();
        Stream? stream = _stream;
        if (stream is not null)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }

        await _disconnected.ConfigureAwait(false);
    }

    private async Task<Stream> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_stream is { } connected)
        {
            return connected;
        }

        await _connectGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_stream is { } raced)
            {
                return raced;
            }

            Stream stream;
            try
            {
                stream = await _connect(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not RevitUnavailableException)
            {
                throw new RevitUnavailableException(NotRunning, ex);
            }

            await ShakeHandsAsync(stream, cancellationToken).ConfigureAwait(false);
            _stream = stream;
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _disconnected = closed.Task;
            _ = Task.Run(() => ReadLoopAsync(stream, closed), CancellationToken.None);
            _log?.Info($"Connected to Revit as {_role}");
            return stream;
        }
        finally
        {
            _connectGate.Release();
        }
    }

    private async Task ShakeHandsAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            var hello = new PipeMessage { Type = MessageTypes.Hello, Body = PipeMessage.ToBody(new Hello(ProtocolInfo.Version, _role)) };
            await PipeFraming.WriteAsync(stream, hello, cancellationToken).ConfigureAwait(false);
            PipeMessage? answer = await PipeFraming.ReadAsync(stream, cancellationToken).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
            if (answer?.Type != MessageTypes.Hello)
            {
                throw new RevitUnavailableException("The add-in didn't answer the hello.");
            }

            int theirs = answer.BodyAs<Hello>().Protocol;
            if (theirs != ProtocolInfo.Version)
            {
                throw new RevitUnavailableException($"The add-in speaks protocol {theirs} and this host {ProtocolInfo.Version}: rebuild both.");
            }
        }
        catch (Exception ex) when (ex is not RevitUnavailableException and not OperationCanceledException)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw new RevitUnavailableException(NotRunning, ex);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task ReadLoopAsync(Stream stream, TaskCompletionSource closed)
    {
        try
        {
            while (await PipeFraming.ReadAsync(stream, _stopping.Token).ConfigureAwait(false) is { } message)
            {
                if (message.Type == MessageTypes.ToolResult && _pending.TryGetValue(message.Id, out TaskCompletionSource<PipeMessage>? waiting))
                {
                    waiting.TrySetResult(message);
                }
                else if (message.Type == MessageTypes.Chat)
                {
                    _ = AnswerChatAsync(stream, message);
                }
                else if (message.Type == MessageTypes.ChatCancel && _chats.TryGetValue(message.Id, out CancellationTokenSource? running))
                {
                    running.Cancel();
                }
                else if (message.Type == MessageTypes.Models)
                {
                    _ = AnswerModelsAsync(stream, message);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or InvalidDataException or JsonException)
        {
            if (!_stopping.IsCancellationRequested)
            {
                _log?.Info($"Pipe closed: {ex.Message}");
            }
        }
        finally
        {
            _stream = null;
            await stream.DisposeAsync().ConfigureAwait(false);
            foreach (TaskCompletionSource<PipeMessage> waiting in _pending.Values)
            {
                waiting.TrySetException(new IOException("Revit closed the connection."));
            }

            _log?.Info("Disconnected from Revit");
            closed.TrySetResult();
        }
    }

    /// <summary>Streams the agent's steps as chat events and ends with the reply (the final answer or question, or the error).</summary>
    private async Task AnswerChatAsync(Stream stream, PipeMessage chat)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
        _chats[chat.Id] = stop;
        PipeMessage reply;
        try
        {
            if (ChatHandler is null)
            {
                throw new InvalidOperationException("This host doesn't answer chat messages.");
            }

            AgentEvent? last = null;
            await foreach (AgentEvent step in ChatHandler(chat.BodyAs<ChatTurn>(), stop.Token).ConfigureAwait(false))
            {
                if (AgentEventKinds.EndsTurn(step.Kind))
                {
                    last = step;
                    break;
                }

                await WriteAsync(stream, new PipeMessage { Type = MessageTypes.ChatEvent, Id = chat.Id, Body = PipeMessage.ToBody(step) }, _stopping.Token).ConfigureAwait(false);
            }

            reply = last is null || last.Kind == AgentEventKinds.Error
                ? new PipeMessage { Type = MessageTypes.ChatReply, Id = chat.Id, Error = last?.Text ?? "The agent ended without an answer." }
                : new PipeMessage { Type = MessageTypes.ChatReply, Id = chat.Id, Body = PipeMessage.ToBody(last) };
        }
        catch (Exception ex) when (ex is not IOException and not ObjectDisposedException)
        {
            if (!_stopping.IsCancellationRequested)
            {
                _log?.Error("Chat failed", ex);
            }

            reply = new PipeMessage { Type = MessageTypes.ChatReply, Id = chat.Id, Error = stop.IsCancellationRequested ? "Stopped." : ex.Message };
        }
        catch (Exception ex)
        {
            _log?.Info($"Chat ended: {ex.Message}");
            return;
        }
        finally
        {
            _chats.TryRemove(chat.Id, out _);
        }

        await SendReplyAsync(stream, reply).ConfigureAwait(false);
    }

    private async Task AnswerModelsAsync(Stream stream, PipeMessage request)
    {
        PipeMessage reply;
        try
        {
            if (ModelsHandler is null)
            {
                throw new InvalidOperationException("This host has no model picker.");
            }

            string? select = request.Body is { ValueKind: JsonValueKind.String } body ? body.GetString() : null;
            ModelList models = await ModelsHandler(select, _stopping.Token).ConfigureAwait(false);
            reply = new PipeMessage { Type = MessageTypes.ModelsReply, Id = request.Id, Body = PipeMessage.ToBody(models) };
        }
        catch (Exception ex)
        {
            _log?.Info($"Models request failed: {ex.Message}");
            reply = new PipeMessage
            {
                Type = MessageTypes.ModelsReply,
                Id = request.Id,
                Error = ex is HttpRequestException { StatusCode: null } ? "Ollama isn't answering at localhost:11434." : ex.Message,
            };
        }

        await SendReplyAsync(stream, reply).ConfigureAwait(false);
    }

    private async Task SendReplyAsync(Stream stream, PipeMessage reply)
    {
        try
        {
            await WriteAsync(stream, reply, _stopping.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            _log?.Info($"Reply not sent: {ex.Message}");
        }
    }

    private async Task WriteAsync(Stream stream, PipeMessage message, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await PipeFraming.WriteAsync(stream, message, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private static async Task<Stream> OpenPipeAsync(string pipeName, CancellationToken cancellationToken)
    {
        // CurrentUserOnly: connects only to a pipe created by this same user
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync(5000, cancellationToken).ConfigureAwait(false);
            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static string FindPipe()
    {
        string[] pipes = FindPipes();
        return pipes.Length > 0 ? pipes[0] : throw new RevitUnavailableException(NotRunning);
    }
}
