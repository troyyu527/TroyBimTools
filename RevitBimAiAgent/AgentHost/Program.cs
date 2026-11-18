using System.Reflection;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost;

/// <summary>Entry point of the Agent Host: reads the command line and starts the requested mode.</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args is ["--version"])
        {
            Console.WriteLine(VersionText());
            return 0;
        }

        Console.Error.WriteLine("Usage: RevitBimAiAgent.AgentHost --version");
        return 2;
    }

    /// <summary>"Revit BIM AI Agent host 0.1.0 (protocol 1)".</summary>
    internal static string VersionText()
    {
        string version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        int plus = version.IndexOf('+');
        return $"Revit BIM AI Agent host {(plus < 0 ? version : version[..plus])} (protocol {ProtocolInfo.Version})";
    }
}
