using System.Reflection;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ModelHealthChecker.ViewModels;
using ModelHealthChecker.Views;

namespace ModelHealthChecker.Commands;

/// <summary>Shows the About dialog. Reads nothing from the model.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class AboutCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        string? version = typeof(AboutCommand).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        var window = new AboutWindow
        {
            DataContext = new AboutViewModel(version, commandData.Application.Application.VersionName),
        };
        // Keep the dialog on top of Revit's main window.
        new WindowInteropHelper(window).Owner = commandData.Application.MainWindowHandle;
        window.ShowDialog();

        return Result.Succeeded;
    }
}
