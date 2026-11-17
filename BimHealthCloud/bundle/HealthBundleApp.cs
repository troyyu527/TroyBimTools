using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace BimHealthCloud.Bundle;

/// <summary>
/// The bundle's entry point in Design Automation's headless Revit. It does nothing yet: Step 1 adds the
/// Design Automation ready event, Step 2 opens the model and runs the health engine.
/// </summary>
public sealed class HealthBundleApp : IExternalDBApplication
{
    public ExternalDBApplicationResult OnStartup(ControlledApplication application) => ExternalDBApplicationResult.Succeeded;

    public ExternalDBApplicationResult OnShutdown(ControlledApplication application) => ExternalDBApplicationResult.Succeeded;
}
