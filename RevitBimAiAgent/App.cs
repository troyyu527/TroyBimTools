using Autodesk.Revit.UI;
using RevitBimAiAgent.Commands;
using TroyBimTools.Common;

namespace RevitBimAiAgent;

/// <summary>Entry point Revit calls at startup; the add-in's composition root.</summary>
public class App : IExternalApplication
{
    public const string PanelName = "BIM AI Agent";
    public const string ProjectName = "RevitBimAiAgent";

    /// <summary>The running instance, for the commands and the in-Revit checks.</summary>
    internal static App? Instance { get; private set; }

    internal FileLog Log { get; private set; } = null!;

    public Result OnStartup(UIControlledApplication application)
    {
        Log = FileLog.ForProject(ProjectName);
        try
        {
            Compose(application);
            Instance = this;
            Log.Info($"Started in {application.ControlledApplication.VersionName}");
            RevitJournal.Comment(application.ControlledApplication, ProjectName, $"loaded, log in {Log.FilePath}");
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            // Also catches a missing package DLL: that fails when Compose is compiled, i.e. inside this try.
            Log.Error("Startup failed", ex);
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

    /// <summary>Creates the ribbon. Kept separate so load errors are caught and logged.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Compose(UIControlledApplication application)
    {
        RibbonTabs.GetOrCreate(application, BrandInfo.RibbonTabName);
        RibbonPanel panel = application.CreateRibbonPanel(BrandInfo.RibbonTabName, PanelName);
        string assembly = typeof(App).Assembly.Location;

        panel.AddItem(new PushButtonData("RevitBimAiAgent.About", "About", assembly, typeof(AboutCommand).FullName)
        {
            ToolTip = "Revit BIM AI Agent: version and what it does",
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        });
    }
}
