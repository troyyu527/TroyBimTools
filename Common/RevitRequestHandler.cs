using Autodesk.Revit.UI;

namespace TroyBimTools.Common;

/// <summary>
/// Runs work on Revit's thread for modeless windows and panes. The Revit API may only be called inside
/// an API context, so a window queues a request here and awaits its result; one ExternalEvent drains
/// the queue (RequestQueue) in order.
/// </summary>
public sealed class RevitRequestHandler : IExternalEventHandler
{
    private readonly RequestQueue<UIApplication> _queue;
    private Action _raise = () => { };

    private RevitRequestHandler()
    {
        _queue = new RequestQueue<UIApplication>(() => _raise());
    }

    /// <summary>Creates the handler and its ExternalEvent. Call it in an API context, e.g. OnStartup.</summary>
    public static RevitRequestHandler Create()
    {
        var handler = new RevitRequestHandler();
        ExternalEvent externalEvent = ExternalEvent.Create(handler);
        handler._raise = () => externalEvent.Raise();
        return handler;
    }

    /// <summary>Queues work for Revit's thread; the task completes with its result or its exception.</summary>
    public Task<T> Enqueue<T>(Func<UIApplication, T> work) => _queue.Enqueue(work);

    /// <summary>Called by Revit in an API context: runs every queued request, oldest first.</summary>
    public void Execute(UIApplication app) => _queue.Drain(app);

    public string GetName() => "Troy BIM Tools request queue";
}
