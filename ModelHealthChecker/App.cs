using Autodesk.Revit.UI;
using ModelHealthChecker.Commands;
using TroyBimTools.Common;

namespace ModelHealthChecker;

/// <summary>Entry point Revit calls at startup; the add-in's composition root.</summary>
public class App : IExternalApplication
{
    public const string PanelName = "Model Health Checker";

    public Result OnStartup(UIControlledApplication application)
    {
        RibbonTabs.GetOrCreate(application, BrandInfo.RibbonTabName);
        RibbonPanel panel = application.CreateRibbonPanel(BrandInfo.RibbonTabName, PanelName);

        var about = new PushButtonData(
            "ModelHealthChecker.About",
            "About",
            typeof(App).Assembly.Location,
            typeof(AboutCommand).FullName)
        {
            ToolTip = "Model Health Checker: version and what it does",
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        };
        panel.AddItem(about);

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
}
