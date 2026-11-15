using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SmartAutoDimensioner.Commands;

/// <summary>
/// Keeps a button enabled even when no model is open (Revit disables add-in buttons on the Home screen by
/// default). Revit loads this class from the button's own assembly, so each add-in has its own copy.
/// </summary>
public class AlwaysAvailable : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories) => true;
}
