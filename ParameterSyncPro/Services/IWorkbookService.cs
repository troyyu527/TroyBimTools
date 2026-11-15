using ParameterSyncPro.Models;

namespace ParameterSyncPro.Services;

/// <summary>The workbook calls the Sync window makes; ExcelWorkbookService implements them, tests fake them.</summary>
public interface IWorkbookService
{
    /// <summary>Writes one worksheet per category (F3).</summary>
    void Export(string path, IReadOnlyList<CategorySheet> sheets);
}
