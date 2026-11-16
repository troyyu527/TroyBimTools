using Autodesk.Revit.DB;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Pick mode's highlight: picked elements drawn solid orange with heavy lines in the view, so they stand out
/// from Revit's own blue selection and hover colours. Used only inside a transaction group that is rolled back.
/// </summary>
public static class PickHighlight
{
    public static readonly Color Orange = new(255, 120, 0);

    /// <summary>Colours the elements (on) or clears their override (off) in one transaction.</summary>
    public static void Set(Document doc, View view, IReadOnlyCollection<long> ids, bool on)
    {
        if (ids.Count == 0)
        {
            return;
        }

        OverrideGraphicSettings style = on ? Style(doc) : new OverrideGraphicSettings();
        using var transaction = new Transaction(doc, "Pick highlight");
        transaction.Start();
        foreach (long id in ids)
        {
            try
            {
                view.SetElementOverrides(new ElementId(id), style);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // an element the view can't override stays in its normal colour; it is still picked
            }
        }

        transaction.Commit();
    }

    /// <summary>The override an element of the view has now (the in-Revit check reads it).</summary>
    public static bool IsHighlighted(View view, long id) =>
        view.GetElementOverrides(new ElementId(id)).ProjectionLineColor is { IsValid: true } c && c.Red == Orange.Red && c.Green == Orange.Green && c.Blue == Orange.Blue;

    private static OverrideGraphicSettings Style(Document doc)
    {
        var style = new OverrideGraphicSettings()
            .SetProjectionLineColor(Orange).SetProjectionLineWeight(8)
            .SetCutLineColor(Orange).SetCutLineWeight(8);
        ElementId? solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
            .FirstOrDefault(f => f.GetFillPattern().IsSolidFill)?.Id;
        if (solid is not null)
        {
            style.SetSurfaceForegroundPatternId(solid).SetSurfaceForegroundPatternColor(Orange)
                .SetCutForegroundPatternId(solid).SetCutForegroundPatternColor(Orange);
        }

        return style;
    }
}
