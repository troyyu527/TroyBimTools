namespace TroyBimTools.Common;

/// <summary>Text shown in an add-in's About dialog. No Revit types, so it is tested and previewed without Revit.</summary>
public sealed class AboutInfo
{
    public AboutInfo(string title, string description, string? informationalVersion, string? revitVersionName)
    {
        Title = title;
        Description = description;
        Version = FormatVersion(informationalVersion);
        Host = string.IsNullOrWhiteSpace(revitVersionName) ? "Not running in Revit" : revitVersionName;
    }

    public string Title { get; }

    public string Description { get; }

    public string Version { get; }

    public string Host { get; }

    /// <summary>"0.1.0+a473852..." (the build adds the git commit) becomes "0.1.0".</summary>
    public static string FormatVersion(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion))
        {
            return "unknown";
        }

        int plus = informationalVersion.IndexOf('+');
        return plus < 0 ? informationalVersion : informationalVersion[..plus];
    }
}
