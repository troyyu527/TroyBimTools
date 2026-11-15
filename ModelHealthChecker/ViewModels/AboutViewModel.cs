namespace ModelHealthChecker.ViewModels;

/// <summary>Text shown in the About dialog. No Revit types, so it is tested and previewed without Revit.</summary>
public class AboutViewModel
{
    public AboutViewModel(string? informationalVersion, string? revitVersionName)
    {
        Version = FormatVersion(informationalVersion);
        Host = string.IsNullOrWhiteSpace(revitVersionName) ? "Not running in Revit" : revitVersionName;
    }

    public string Title => "Model Health Checker";

    public string Description =>
        "Checks a Revit model against rules, lists the issues with a health score, " +
        "and shows you where they are. It only checks: it never changes model data.";

    public string Version { get; }

    public string Host { get; }

    /// <summary>"0.1.0+a473852..." (the build adds the git commit) becomes "0.1.0".</summary>
    internal static string FormatVersion(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion))
        {
            return "unknown";
        }

        int plus = informationalVersion.IndexOf('+');
        return plus < 0 ? informationalVersion : informationalVersion[..plus];
    }
}
