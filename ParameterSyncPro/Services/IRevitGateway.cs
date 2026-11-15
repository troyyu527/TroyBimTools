using ParameterSyncPro.Models;

namespace ParameterSyncPro.Services;

/// <summary>
/// What the Sync window asks of Revit. Every call runs on Revit's thread through the ExternalEvent queue,
/// so the window stays modeless; tests and the UI preview use a fake.
/// </summary>
public interface IRevitGateway
{
    /// <summary>The active document's model categories that have elements, with counts (F2).</summary>
    Task<IReadOnlyList<CategoryInfo>> GetCategoriesAsync();

    /// <summary>A category's instance and type parameters (F2), e.g. for "OST_Doors".</summary>
    Task<IReadOnlyList<ParameterInfo>> GetParametersAsync(string builtInCategory);

    /// <summary>One category's export data: every element with the chosen parameters' values (F3).</summary>
    Task<CategorySheet> ReadSheetAsync(CategoryInfo category, IReadOnlyList<ParameterInfo> parameters);

    /// <summary>The model's side of an imported sheet: its elements by UniqueId, their parameters and values (F4).</summary>
    /// <summary>Applies the plan in one undoable "Parameter Sync" (F6); the only call that changes the model.</summary>
    Task<SyncResult> ApplyAsync(SyncPlan plan);

    Task<ModelSide> ReadModelSideAsync(IReadOnlyCollection<string> uniqueIds, IReadOnlyList<(string Key, bool IsType)> columns);
}
