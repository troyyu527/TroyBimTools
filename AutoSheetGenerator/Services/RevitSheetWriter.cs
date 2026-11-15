using Autodesk.Revit.DB;

namespace AutoSheetGenerator.Services;

/// <summary>
/// Creates sheets. Step 1: one sheet in its own transaction, the number checked against the project first,
/// because ViewSheet.Create makes the sheet before its number is set (the concept's orphan-sheet bug).
/// </summary>
public sealed class RevitSheetWriter
{
    /// <summary>Creates one sheet; returns its id. Throws InvalidOperationException if the number is taken.</summary>
    public long CreateOne(Document doc, string number, string name, long titleBlockTypeId)
    {
        bool taken = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
            .Any(s => string.Equals(s.SheetNumber, number, StringComparison.OrdinalIgnoreCase));
        if (taken)
        {
            throw new InvalidOperationException($"Sheet number \"{number}\" already exists.");
        }

        using var transaction = new Transaction(doc, $"Create sheet {number}");
        transaction.Start();
        var symbol = (FamilySymbol)doc.GetElement(new ElementId(titleBlockTypeId));
        if (!symbol.IsActive)
        {
            symbol.Activate();
        }

        ViewSheet sheet = ViewSheet.Create(doc, symbol.Id);
        sheet.SheetNumber = number;
        sheet.Name = name;
        transaction.Commit();
        return sheet.Id.Value;
    }
}
