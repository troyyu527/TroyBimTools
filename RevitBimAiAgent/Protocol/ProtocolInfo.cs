namespace RevitBimAiAgent.Protocol;

/// <summary>The pipe protocol's version and pipe names: the add-in and the host refuse to talk when versions differ.</summary>
public static class ProtocolInfo
{
    public const int Version = 1;

    /// <summary>Every add-in pipe starts with this; the rest is Revit's process id.</summary>
    public const string PipeNamePrefix = "TroyBimTools.RevitBimAiAgent.";

    /// <summary>The pipe the add-in serves in the Revit process <paramref name="revitProcessId"/>.</summary>
    public static string PipeName(int revitProcessId) => PipeNamePrefix + revitProcessId;
}
