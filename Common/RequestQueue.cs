using System.Collections.Concurrent;

namespace TroyBimTools.Common;

/// <summary>
/// A thread-safe queue of work that one thread drains later, with a task per request for its result.
/// No Revit types: RevitRequestHandler drains it on Revit's thread, and unit tests drain it directly.
/// </summary>
public sealed class RequestQueue<TContext>
{
    private readonly ConcurrentQueue<Action<TContext>> _queue = new();
    private readonly Action _signal;

    /// <param name="signal">Called after each Enqueue, e.g. to raise the ExternalEvent.</param>
    public RequestQueue(Action signal)
    {
        _signal = signal;
    }

    /// <summary>Queues work; the task completes with its result or its exception once drained.</summary>
    public Task<T> Enqueue<T>(Func<TContext, T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Enqueue(context =>
        {
            try
            {
                completion.SetResult(work(context));
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });
        _signal();
        return completion.Task;
    }

    /// <summary>Runs every queued request, oldest first, on the calling thread.</summary>
    public void Drain(TContext context)
    {
        while (_queue.TryDequeue(out Action<TContext>? request))
        {
            request(context);
        }
    }
}
