using Autodesk.Revit.UI;

namespace TroyBimTools.Common;

/// <summary>
/// Runs work on Revit's thread for modeless windows and panes. The Revit API may only be called inside
/// an API context, so a window queues a request here and awaits its result; one ExternalEvent drains
/// the queue (RequestQueue) in order.
/// A request that fails with a bug (not a message meant for the user, see ErrorReport.IsExpected) is reported
/// while still in the API context: the full report goes to the add-in's log, one line to Revit's journal, and
/// the user sees the error dialog. The caller still gets the exception, as before.
/// </summary>
public sealed class RevitRequestHandler : IExternalEventHandler
{
    private readonly RequestQueue<UIApplication> _queue;
    private readonly string _product;
    private readonly FileLog? _log;
    private Action _raise = () => { };

    private readonly string _version;

    private RevitRequestHandler(string product, string version, FileLog? log)
    {
        _product = product;
        _version = version;
        _log = log;
        _queue = new RequestQueue<UIApplication>(() => _raise(), Report);
    }

    /// <summary>When false, bugs are logged and journaled but no dialog is shown (the unattended checks).</summary>
    public static bool ShowErrorDialog { get; set; } = true;

    /// <summary>Creates the handler and its ExternalEvent. Call it in an API context, e.g. OnStartup.</summary>
    /// <param name="product">The add-in's name, for its error reports and journal lines.</param>
    /// <param name="log">The add-in's log; null = no error reports.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static RevitRequestHandler Create(string product = "Troy BIM Tools", FileLog? log = null)
    {
        // the add-in calling Create: its version goes in the error reports
        string version = System.Reflection.Assembly.GetCallingAssembly().GetName().Version?.ToString() ?? "?";
        var handler = new RevitRequestHandler(product, version, log);
        ExternalEvent externalEvent = ExternalEvent.Create(handler);
        handler._raise = () => externalEvent.Raise();
        return handler;
    }

    /// <summary>Queues work for Revit's thread; the task completes with its result or its exception.</summary>
    public Task<T> Enqueue<T>(Func<UIApplication, T> work) => _queue.Enqueue(work);

    /// <summary>Called by Revit in an API context: runs every queued request, oldest first.</summary>
    public void Execute(UIApplication app) => _queue.Drain(app);

    public string GetName() => $"{_product} request queue";

    private void Report(UIApplication app, Exception error)
    {
        if (_log is null || ErrorReport.IsExpected(error))
        {
            return;
        }

        var report = new ErrorReport(_product, _version, $"{app.Application.VersionName} ({app.Application.VersionBuild})",
            ErrorReport.ActionOf(error), error, DateTime.Now);
        _log.Error(report.ToText());
        RevitJournal.Comment(app.Application, _product, $"{report.Summary} (details in {_log.FilePath})");
        if (ShowErrorDialog)
        {
            ErrorDialog.Show(report, _log.FilePath);
        }
    }
}
