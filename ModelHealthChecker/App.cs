using System.IO;
using Autodesk.Revit.UI;
using ModelHealthChecker.Commands;
using ModelHealthChecker.Engine.Services;
using ModelHealthChecker.Services;
using ModelHealthChecker.ViewModels;
using ModelHealthChecker.Views;
using TroyBimTools.Common;

namespace ModelHealthChecker;

/// <summary>Entry point Revit calls at startup; the add-in's composition root.</summary>
public class App : IExternalApplication
{
    public const string PanelName = "Model Health Checker";
    public const string ProjectName = "ModelHealthChecker";

    /// <summary>The running instance, for the in-Revit checks (they need the live services).</summary>
    internal static App? Instance { get; private set; }

    internal FileLog Log { get; private set; } = null!;
    internal RevitRequestHandler Requests { get; private set; } = null!;
    internal IRevitUiActions UiActions { get; private set; } = null!;

    /// <summary>The pane's view model (the in-Revit checks drive the pane through it, like a user would).</summary>
    internal HealthViewModel PaneViewModel { get; private set; } = null!;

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

    /// <summary>Creates the services, the pane and the ribbon. Kept separate so load errors are caught and logged.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Compose(UIControlledApplication application)
    {
        Requests = RevitRequestHandler.Create(ProjectName, Log);
        string folder = Path.GetDirectoryName(typeof(App).Assembly.Location)!;
        UiActions = new RevitUiActions(Requests, Log, new ScanService(new RevitElementReader(), new RevitWarningReader()),
            new RuleStore(), RuleStore.DefaultRulesPath(folder));

        PaneViewModel = new HealthViewModel(UiActions, new RevitUserPrompts(), new ExcelReportWriter(), HistoryStore.ForCurrentUser());
        var pane = new HealthPane { DataContext = PaneViewModel };
        application.RegisterDockablePane(HealthPaneProvider.PaneId, PanelName, new HealthPaneProvider(pane));

        CreateRibbon(application);
    }

    public Result OnShutdown(UIControlledApplication application)
    {
        (UiActions as RevitUiActions)?.StopLive();
        return Result.Succeeded;
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        RibbonTabs.GetOrCreate(application, BrandInfo.RibbonTabName);
        RibbonPanel panel = application.CreateRibbonPanel(BrandInfo.RibbonTabName, PanelName);
        string assembly = typeof(App).Assembly.Location;
        // No availability class on Health Pane: Revit's default keeps it disabled until a model is
        // open, because Revit creates dockable panes only when the first model view opens.
        panel.AddItem(new PushButtonData("ModelHealthChecker.ShowPane", "Health\nPane", assembly,
            typeof(ShowHealthPaneCommand).FullName)
        {
            ToolTip = "Show the Model Health Checker pane (open a model first)",
        });

        panel.AddItem(new PushButtonData("ModelHealthChecker.About", "About", assembly, typeof(AboutCommand).FullName)
        {
            ToolTip = "Model Health Checker: version and what it does",
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        });
    }
}
