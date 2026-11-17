namespace SmartAutoDimensioner.Models;

/// <summary>
/// The pane's choices saved in the project (.rvt) by each Run, so everyone who opens the project starts with the
/// same targets, offset and dimension type. The dimension type is kept by name: names are what users choose
/// by, and a type re-created with the same name still matches.
/// </summary>
public sealed record ProjectSettings(DimensionTargets Targets, double OffsetInches, string? DimensionTypeName)
{
    /// <summary>The offset of a run request in paper inches, on the pane's 1/16" steps.</summary>
    public static double InchesOf(double offsetPaperMm) => Math.Round(offsetPaperMm / PaperInches.ToMm(1) * 16) / 16;
}

/// <summary>The settings saved in the active project (null: none yet), and which project that is.</summary>
public sealed record SavedSettings(string Project, ProjectSettings? Settings);
