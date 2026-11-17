using System.Windows.Interop;
using Autodesk.Revit.UI;
using ParameterSyncPro.Commands;
using ParameterSyncPro.Services;
using ParameterSyncPro.ViewModels;
using ParameterSyncPro.Views;
using TroyBimTools.Common;

namespace ParameterSyncPro;

/// <summary>Entry point Revit calls at startup; the add-in's composition root.</summary>
public class App : IExternalApplication
{
    public const string PanelName = "Parameter Sync";
    public const string ProjectName = "ParameterSyncPro";

    /// <summary>The running instance, for the commands and the in-Revit checks.</summary>
    internal static App? Instance { get; private set; }

    internal FileLog Log { get; private set; } = null!;
    internal RevitRequestHandler Requests { get; private set; } = null!;
    internal IRevitGateway Gateway { get; private set; } = null!;

    /// <summary>The open Sync window, if any (one at a time).</summary>
    internal SyncWindow? Window { get; private set; }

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

    public Result OnShutdown(UIControlledApplication application)
    {
        Window?.Close();
        return Result.Succeeded;
    }

    /// <summary>Shows the modeless Sync window on top of Revit, creating it the first time.</summary>
    internal SyncWindow ShowSyncWindow(IntPtr revitWindow)
    {
        if (Window is null)
        {
            Window = new SyncWindow { DataContext = new SyncViewModel(Gateway, new ExcelWorkbookService(), new UserPrompts(), Log.Info) };
            new WindowInteropHelper(Window).Owner = revitWindow;
            Window.Closed += (_, _) => Window = null;
        }

        Window.Show();
        Window.Activate();
        return Window;
    }

    /// <summary>Creates the services and the ribbon. Kept separate so load errors are caught and logged.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Compose(UIControlledApplication application)
    {
        Requests = RevitRequestHandler.Create(ProjectName, Log);
        Gateway = new RevitGateway(Requests, new RevitModelReader(), new RevitParameterWriter());

        RibbonTabs.GetOrCreate(application, BrandInfo.RibbonTabName);
        RibbonPanel panel = application.CreateRibbonPanel(BrandInfo.RibbonTabName, PanelName);
        string assembly = typeof(App).Assembly.Location;

        // No availability class: Revit keeps the button disabled until a model is open.
        panel.AddItem(new PushButtonData("ParameterSyncPro.Open", "Parameter\nSync", assembly, typeof(OpenSyncCommand).FullName)
        {
            ToolTip = "Export parameters to Excel and import them back with a preview (open a model first)",
        });

        panel.AddItem(new PushButtonData("ParameterSyncPro.About", "About", assembly, typeof(AboutCommand).FullName)
        {
            ToolTip = "Parameter Sync Pro: version and what it does",
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        });
    }
}
