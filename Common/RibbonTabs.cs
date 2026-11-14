using Autodesk.Revit.UI;

namespace TroyBimTools.Common;

/// <summary>The ribbon tab shared by all Troy BIM Tools add-ins.</summary>
public static class RibbonTabs
{
    /// <summary>
    /// Creates the tab unless another Troy BIM Tools add-in already did.
    /// Revit has no "does this tab exist" call, and CreateRibbonTab throws for a name that exists.
    /// </summary>
    public static void GetOrCreate(UIControlledApplication application, string tabName) =>
        GetOrCreate(application.CreateRibbonTab, tabName);

    internal static void GetOrCreate(Action<string> createTab, string tabName)
    {
        try
        {
            createTab(tabName);
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            // Already created by another add-in in this Revit session: use it.
        }
    }
}
