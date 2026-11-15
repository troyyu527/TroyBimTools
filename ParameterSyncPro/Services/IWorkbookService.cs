using ParameterSyncPro.Models;

namespace ParameterSyncPro.Services;

/// <summary>The workbook calls the Sync window makes; ExcelWorkbookService implements them, tests fake them.</summary>
public interface IWorkbookService
{
    /// <summary>Writes one worksheet per category (F3).</summary>
    void Export(string path, IReadOnlyList<CategorySheet> sheets);

    /// <summary>Reads a workbook back (F4); sheets that can't be read are listed in <paramref name="problems"/>.</summary>
    IReadOnlyList<ImportedSheet> Read(string path, List<string> problems);
}
