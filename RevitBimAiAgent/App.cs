using Autodesk.Revit.UI;
using RevitBimAiAgent.Commands;
using RevitBimAiAgent.Protocol;
using RevitBimAiAgent.Services;
using RevitBimAiAgent.ViewModels;
using RevitBimAiAgent.Views;
using TroyBimTools.Common;

namespace RevitBimAiAgent;

/// <summary>Entry point Revit calls at startup; the add-in's composition root.</summary>
public class App : IExternalApplication
{
    public const string PanelName = "BIM AI Agent";
    public const string PaneTitle = "BIM AI Agent";
    public const string ProjectName = "RevitBimAiAgent";

    /// <summary>The running instance, for the commands and the in-Revit checks.</summary>
    internal static App? Instance { get; private set; }

    internal FileLog Log { get; private set; } = null!;
    internal RevitRequestHandler Requests { get; private set; } = null!;
    internal AgentPipeServer Pipe { get; private set; } = null!;

    /// <summary>Runs the hosts' tool calls (the in-Revit checks call it directly to time each tool).</summary>
    internal RevitToolExecutor Tools { get; private set; } = null!;
    internal HostLauncher Launcher { get; private set; } = null!;

    /// <summary>Change plans: built by the change tools, previewed in the view, applied or cancelled in the pane.</summary>
    internal PlanService Plans { get; private set; } = null!;

    /// <summary>The pane's view model (the in-Revit checks drive the pane through it, like a user would).</summary>
    internal AgentPaneViewModel PaneViewModel { get; private set; } = null!;

    public Result OnStartup(UIControlledApplication application)
    {
        Log = FileLog.ForProject(ProjectName);
        try
        {
            Compose(application);
            Instance = this;
            Log.Info($"Started in {application.ControlledApplication.VersionName}; pipe {Pipe.PipeName}");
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

    /// <summary>Closing the pipe makes the Agent Host exit by itself.</summary>
    public Result OnShutdown(UIControlledApplication application)
    {
        Launcher?.Dispose();
        Pipe?.Dispose();
        return Result.Succeeded;
    }

    /// <summary>Creates the services, the pane and the ribbon. Kept separate so load errors are caught and logged.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Compose(UIControlledApplication application)
    {
        Requests = RevitRequestHandler.Create(ProjectName, Log);
        string pipeName = ProtocolInfo.PipeName(Environment.ProcessId);
        Plans = new PlanService(Requests, new PlanBoard());
        Tools = new RevitToolExecutor(Requests, Plans);
        Pipe = new AgentPipeServer(pipeName, Tools.RunAsync, Log.Info);
        Pipe.Start();
        Launcher = new HostLauncher(HostLauncher.DefaultHostPath, pipeName, Log.Info);

        var pane = new AgentPane();
        PaneViewModel = new AgentPaneViewModel(new AgentLink(Pipe, Launcher), action => pane.Dispatcher.BeginInvoke(action), Plans.Board, Plans);
        pane.DataContext = PaneViewModel;
        application.RegisterDockablePane(AgentPaneProvider.PaneId, PaneTitle, new AgentPaneProvider(pane));
        // Revit may show the pane by itself (it remembers it was open): start the agent then too
        application.DockableFrameVisibilityChanged += (_, e) =>
        {
            if (e.PaneId == AgentPaneProvider.PaneId && e.DockableFrameShown)
            {
                PaneViewModel.Opened();
            }
        };

        RibbonTabs.GetOrCreate(application, BrandInfo.RibbonTabName);
        RibbonPanel panel = application.CreateRibbonPanel(BrandInfo.RibbonTabName, PanelName);
        string assembly = typeof(App).Assembly.Location;

        // No availability class: Revit creates dockable panes only when the first model view opens.
        panel.AddItem(new PushButtonData("RevitBimAiAgent.ShowPane", "Agent\nPane", assembly, typeof(ShowAgentPaneCommand).FullName)
        {
            ToolTip = "Show the BIM AI Agent pane (open a model first)",
        });

        panel.AddItem(new PushButtonData("RevitBimAiAgent.About", "About", assembly, typeof(AboutCommand).FullName)
        {
            ToolTip = "Revit BIM AI Agent: version and what it does",
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        });
    }
}
