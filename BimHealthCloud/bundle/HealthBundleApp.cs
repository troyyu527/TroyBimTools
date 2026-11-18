using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using DesignAutomationFramework;

namespace BimHealthCloud.Bundle;

/// <summary>
/// The bundle's entry point in Design Automation's headless Revit. When Design Automation has opened the
/// input model it raises its ready event; the handler writes the result file the activity uploads.
/// Step 1 (spike): count the model's walls into count.json. Step 2: run the health engine.
/// </summary>
public sealed class HealthBundleApp : IExternalDBApplication
{
    public ExternalDBApplicationResult OnStartup(ControlledApplication application)
    {
        DesignAutomationBridge.DesignAutomationReadyEvent += OnReady;
        return ExternalDBApplicationResult.Succeeded;
    }

    public ExternalDBApplicationResult OnShutdown(ControlledApplication application)
    {
        DesignAutomationBridge.DesignAutomationReadyEvent -= OnReady;
        return ExternalDBApplicationResult.Succeeded;
    }

    private static void OnReady(object? sender, DesignAutomationReadyEventArgs e)
    {
        Document doc = e.DesignAutomationData.RevitDoc
            ?? throw new InvalidOperationException("Design Automation opened no model: check the activity's input argument.");
        int walls = new FilteredElementCollector(doc).OfClass(typeof(Wall)).GetElementCount();
        File.WriteAllText(WallCount.FileName, WallCount.ToJson(walls, doc.Application.VersionNumber, doc.Application.VersionBuild));
        Console.WriteLine($"Counted {walls} walls; wrote {WallCount.FileName}.");
        e.Succeeded = true;
    }
}
