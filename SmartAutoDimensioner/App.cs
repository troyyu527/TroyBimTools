using Autodesk.Revit.UI;
using SmartAutoDimensioner.Commands;
using SmartAutoDimensioner.Services;
using SmartAutoDimensioner.ViewModels;
using SmartAutoDimensioner.Views;
using TroyBimTools.Common;

namespace SmartAutoDimensioner;

/// <summary>Entry point Revit calls at startup; the add-in's composition root.</summary>
public class App : IExternalApplication
{
    public const string PanelName = "Dimensions";
    public const string PaneTitle = "Smart Auto-Dimensioner";
    public const string ProjectName = "SmartAutoDimensioner";

    /// <summary>The running instance, for the commands and the in-Revit checks.</summary>
    internal static App? Instance { get; private set; }

    internal FileLog Log { get; private set; } = null!;
    internal RevitRequestHandler Requests { get; private set; } = null!;
    internal IRevitGateway Gateway { get; private set; } = null!;

    /// <summary>The pane's view model (the in-Revit checks drive the pane through it, like a user would).</summary>
    internal DimensionViewModel PaneViewModel { get; private set; } = null!;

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

    /// <summary>Creates the services, the pane and the ribbon. Kept separate so load errors are caught and logged.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Compose(UIControlledApplication application)
    {
        // Revit stopped during a pick last time: put the user's selection colour back (no orange outside Pick)
        application.ControlledApplication.ApplicationInitialized += (_, _) => PickColor.RestoreAfterCrash();
        Requests = RevitRequestHandler.Create(ProjectName, Log);
        Gateway = new RevitGateway(Requests, new RevitViewReader(), new RevitDimensionWriter(new ReferenceFinder()));

        PaneViewModel = new DimensionViewModel(Gateway, Log.Info);
        var pane = new DimensionPane { DataContext = PaneViewModel };
        application.RegisterDockablePane(DimensionPaneProvider.PaneId, PaneTitle, new DimensionPaneProvider(pane));

        RibbonTabs.GetOrCreate(application, BrandInfo.RibbonTabName);
        RibbonPanel panel = application.CreateRibbonPanel(BrandInfo.RibbonTabName, PanelName);
        string assembly = typeof(App).Assembly.Location;

        // No availability class: Revit keeps the button disabled until a model is open, because Revit
        // creates dockable panes only when the first model view opens (Health Checker Step 1 finding).
        panel.AddItem(new PushButtonData("SmartAutoDimensioner.ShowPane", "Dimension\nPane", assembly, typeof(ShowDimensionPaneCommand).FullName)
        {
            ToolTip = "Show the Smart Auto-Dimensioner pane (open a model first)",
        });

        panel.AddItem(new PushButtonData("SmartAutoDimensioner.About", "About", assembly, typeof(AboutCommand).FullName)
        {
            ToolTip = "Smart Auto-Dimensioner: version and what it does",
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        });
    }
}
