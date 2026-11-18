using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using DesignAutomationFramework;
using ModelHealthChecker.Engine.Models;
using ModelHealthChecker.Engine.Services;

namespace BimHealthCloud.Bundle;

/// <summary>
/// The bundle's entry point in Design Automation's headless Revit. When Design Automation has opened the
/// input model it raises its ready event; the handler runs the Model Health Checker's engine on the whole
/// model (the same ScanService as the desktop add-in) and writes scan-result.json. It only reads the model.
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
        var scanner = new ScanService(new RevitElementReader(), new RevitWarningReader());
        ScanJob.Run(Directory.GetCurrentDirectory(), rules => scanner.Scan(doc, rules, ScanScope.WholeModel), Console.WriteLine);
        e.Succeeded = true;
    }
}
