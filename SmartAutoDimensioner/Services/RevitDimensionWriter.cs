using Autodesk.Revit.DB;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Creates the planned strings in a plan view (F7): one TransactionGroup, assimilated, so the user undoes the
/// whole run in one step; each string in its own SubTransaction, so a string Revit refuses rolls back alone.
/// Each created dimension's segments are read back and compared with the plan (N2).
/// </summary>
public sealed class RevitDimensionWriter
{
    public const string UndoName = "Smart Auto-Dimension";
    private const double MmPerFoot = 304.8;

    private readonly ReferenceFinder _finder;

    public RevitDimensionWriter(ReferenceFinder finder) => _finder = finder;

    /// <summary>Creates the strings in the view; dimensionTypeId null uses the project's default linear type.</summary>
    public (IReadOnlyList<CreatedDimension> Created, IReadOnlyList<FailedString> Failed) Write(Document doc, ViewPlan view,
        IReadOnlyList<DimensionString> strings, ElementId? dimensionTypeId = null)
    {
        var created = new List<CreatedDimension>();
        var failed = new List<FailedString>();
        if (strings.Count == 0)
        {
            return (created, failed);
        }

        DimensionType? type = dimensionTypeId is null ? null : doc.GetElement(dimensionTypeId) as DimensionType;
        double z = view.GenLevel?.Elevation ?? 0;

        using var group = new TransactionGroup(doc, UndoName);
        group.Start();
        using var transaction = new Transaction(doc, UndoName);
        FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(new DeleteWarnings());
        transaction.SetFailureHandlingOptions(options);
        transaction.Start();

        foreach (DimensionString planned in strings)
        {
            using var sub = new SubTransaction(doc);
            sub.Start();
            try
            {
                var references = new ReferenceArray();
                foreach (RefKey key in planned.Refs)
                {
                    var (reference, problem) = _finder.Find(doc, key);
                    if (reference is null)
                    {
                        throw new InvalidOperationException(problem);
                    }

                    references.Append(reference);
                }

                XYZ start = Xyz(planned.LineStart, z), end = Xyz(planned.LineEnd, z);
                Line line = Line.CreateBound(start, end);
                Dimension dimension = type is null
                    ? doc.Create.NewDimension(view, line, references)
                    : doc.Create.NewDimension(view, line, references, type);
                created.Add(new CreatedDimension(planned.Label, dimension.Id.Value, planned.Segments, Measured(dimension)));
                sub.Commit();
            }
            catch (Exception ex)
            {
                sub.RollBack();
                failed.Add(new FailedString(planned.Label, ex.Message));
            }
        }

        if (transaction.Commit() != TransactionStatus.Committed)
        {
            group.RollBack();
            return (Array.Empty<CreatedDimension>(), strings.Select(s => new FailedString(s.Label, "Revit rolled the run back")).ToList());
        }

        group.Assimilate();
        return (created, failed);
    }

    /// <summary>The dimension's segment values in mm (one value when it has a single segment).</summary>
    public static IReadOnlyList<double> Measured(Dimension dimension) =>
        dimension.NumberOfSegments > 1
            ? dimension.Segments.Cast<DimensionSegment>().Select(s => (s.Value ?? double.NaN) * MmPerFoot).ToList()
            : new[] { (dimension.Value ?? double.NaN) * MmPerFoot };

    private static XYZ Xyz(Pt2 p, double z) => new(p.X / MmPerFoot, p.Y / MmPerFoot, z);

    /// <summary>Deletes warnings so no dialog cancels the run; errors still roll back.</summary>
    private sealed class DeleteWarnings : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
        {
            foreach (FailureMessageAccessor message in failures.GetFailureMessages())
            {
                if (message.GetSeverity() == FailureSeverity.Warning)
                {
                    failures.DeleteWarning(message);
                }
            }

            return FailureProcessingResult.Continue;
        }
    }
}
