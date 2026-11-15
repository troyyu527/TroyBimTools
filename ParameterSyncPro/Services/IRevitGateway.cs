namespace ParameterSyncPro.Services;

/// <summary>
/// What the Sync window asks of Revit. Every call runs on Revit's thread through the ExternalEvent queue,
/// so the window stays modeless; tests and the UI preview use a fake.
/// </summary>
public interface IRevitGateway
{
    /// <summary>How many elements (not types) the active document has in a category, e.g. "OST_Doors".</summary>
    Task<int> CountElementsAsync(string builtInCategory);
}
