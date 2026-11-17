using System.Windows.Interop;
using AutoSheetGenerator.Commands;
using AutoSheetGenerator.Services;
using AutoSheetGenerator.ViewModels;
using AutoSheetGenerator.Views;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace AutoSheetGenerator;

/// <summary>Entry point Revit calls at startup; the add-in's composition root.</summary>
public class App : IExternalApplication
{
    public const string PanelName = "Sheets";
    public const string ProjectName = "AutoSheetGenerator";

    /// <summary>The running instance, for the commands and the in-Revit checks.</summary>
    internal static App? Instance { get; private set; }

    internal FileLog Log { get; private set; } = null!;
    internal RevitRequestHandler Requests { get; private set; } = null!;
    internal IRevitGateway Gateway { get; private set; } = null!;

    /// <summary>The open window, if any (one at a time).</summary>
    internal SheetWindow? Window { get; private set; }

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

    /// <summary>Shows the modeless window on top of Revit, creating it the first time.</summary>
    internal SheetWindow ShowSheetWindow(IntPtr revitWindow)
    {
        if (Window is null)
        {
            Window = new SheetWindow { DataContext = new SheetViewModel(Gateway, new SheetListReader(), new UserPrompts(), Log.Info) };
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
        Gateway = new RevitGateway(Requests, new RevitProjectReader(), new RevitSheetWriter());

        RibbonTabs.GetOrCreate(application, BrandInfo.RibbonTabName);
        RibbonPanel panel = application.CreateRibbonPanel(BrandInfo.RibbonTabName, PanelName);
        string assembly = typeof(App).Assembly.Location;

        // No availability class: Revit keeps the button disabled until a model is open.
        panel.AddItem(new PushButtonData("AutoSheetGenerator.Open", "Auto\nSheets", assembly, typeof(OpenSheetsCommand).FullName)
        {
            ToolTip = "Create sheets from a sheet list, with a preview first (open a model first)",
        });

        panel.AddItem(new PushButtonData("AutoSheetGenerator.About", "About", assembly, typeof(AboutCommand).FullName)
        {
            ToolTip = "Auto-Sheet Generator: version and what it does",
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        });
    }
}
