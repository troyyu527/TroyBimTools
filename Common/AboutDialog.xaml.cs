using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using Autodesk.Revit.UI;

namespace TroyBimTools.Common;

/// <summary>The shared About dialog: version from the add-in's assembly, host from Revit.</summary>
public partial class AboutDialog : Window
{
    public AboutDialog(AboutInfo info)
    {
        InitializeComponent();
        DataContext = info;
    }

    /// <summary>Shows the dialog on top of Revit's main window for the add-in that <paramref name="addIn"/> belongs to.</summary>
    public static void Show(UIApplication app, Assembly addIn, string title, string description)
    {
        string? version = addIn.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var dialog = new AboutDialog(new AboutInfo(title, description, version, app.Application.VersionName));
        new WindowInteropHelper(dialog).Owner = app.MainWindowHandle;
        dialog.ShowDialog();
    }
}
