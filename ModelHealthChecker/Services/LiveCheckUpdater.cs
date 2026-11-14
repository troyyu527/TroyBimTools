using System.Diagnostics;
using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Services;

/// <summary>
/// Live mode's Dynamic Model Update hook (F9). Revit calls Execute inside the user's transaction; it only
/// reports which elements changed and returns. It never reads parameters or edits anything there — the
/// pane re-checks later through the ExternalEvent — so an edit pays almost nothing (N4) and an exception
/// can't make Revit disable the updater.
/// </summary>
public sealed class LiveCheckUpdater : IUpdater
{
    public static readonly Guid UpdaterGuid = new("3b7c1d5e-9a2f-4c61-8e0d-6f4a2b9c7e13");

    private readonly UpdaterId _id;

    public LiveCheckUpdater(AddInId addInId)
    {
        _id = new UpdaterId(addInId, UpdaterGuid);
    }

    /// <summary>Raised on Revit's thread with the elements one transaction changed.</summary>
    public event Action<LiveChangeSet>? Changed;

    /// <summary>How long the last Execute took, in microseconds (N4 is measured with this).</summary>
    public double LastExecuteMicroseconds { get; private set; }

    public void Execute(UpdaterData data)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            var changes = new LiveChangeSet(
                data.GetModifiedElementIds().Select(id => id.Value).ToList(),
                data.GetAddedElementIds().Select(id => id.Value).ToList(),
                data.GetDeletedElementIds().Select(id => id.Value).ToList());
            Changed?.Invoke(changes);
        }
        catch (Exception)
        {
            // Never let an exception reach Revit: it would disable the updater for the session.
        }
        finally
        {
            LastExecuteMicroseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds * 1000;
        }
    }

    public UpdaterId GetUpdaterId() => _id;

    public ChangePriority GetChangePriority() => ChangePriority.Annotations;

    public string GetUpdaterName() => "Model Health Checker live check";

    public string GetAdditionalInformation() =>
        "Reports changed elements to the Model Health Checker pane while live mode is on. It changes nothing.";

    /// <summary>Registers the updater (optional, so models open fine where the add-in is missing) with its triggers.</summary>
    public void Register(IEnumerable<BuiltInCategory> categories)
    {
        if (UpdaterRegistry.IsUpdaterRegistered(_id))
        {
            return;
        }

        UpdaterRegistry.RegisterUpdater(this, isOptional: true);
        var filter = new ElementMulticategoryFilter(categories.ToList()); // matches the types of these categories too
        UpdaterRegistry.AddTrigger(_id, filter, Element.GetChangeTypeAny());
        UpdaterRegistry.AddTrigger(_id, filter, Element.GetChangeTypeElementAddition());
        UpdaterRegistry.AddTrigger(_id, filter, Element.GetChangeTypeElementDeletion());
    }

    public void Unregister()
    {
        if (UpdaterRegistry.IsUpdaterRegistered(_id))
        {
            UpdaterRegistry.UnregisterUpdater(_id);
        }
    }

    public bool IsRegistered => UpdaterRegistry.IsUpdaterRegistered(_id);
}
