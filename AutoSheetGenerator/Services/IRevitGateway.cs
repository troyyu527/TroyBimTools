using AutoSheetGenerator.Models;

namespace AutoSheetGenerator.Services;

/// <summary>
/// What the window asks of Revit. Every call runs on Revit's thread through the ExternalEvent queue, so the
/// window stays modeless; tests and the UI preview use a fake.
/// </summary>
public interface IRevitGateway
{
    /// <summary>Title blocks, sheets, views and Project Information of the active document.</summary>
    Task<ProjectSnapshot> ReadProjectAsync();

    /// <summary>Step 1 spike: creates one sheet; returns its id.</summary>
    Task<long> CreateSheetAsync(string number, string name, long titleBlockTypeId);
}
