using System.IO;
using System.Text;

namespace TroyBimTools.Common;

/// <summary>
/// What went wrong, written so a user can paste it to the developer: the add-in and Revit versions, what the
/// add-in was doing, and the exception with its stack trace. It holds no project names, file paths or user
/// names, so it is safe to send outside the firm.
/// </summary>
public sealed record ErrorReport(string Product, string ProductVersion, string RevitVersion, string Action, Exception Error, DateTime When)
{
    /// <summary>
    /// A message meant for the user (a wrong view, no model open, a cancelled pick) rather than a bug: the add-in
    /// throws InvalidOperationException or InvalidDataException with a readable text for those, and a cancelled
    /// Revit pick throws Autodesk's OperationCanceledException (matched by name, so this needs no Revit DLL).
    /// </summary>
    public static bool IsExpected(Exception error) => error switch
    {
        System.OperationCanceledException => true,
        InvalidOperationException => true,
        InvalidDataException => true,
        _ => error.GetType().FullName == "Autodesk.Revit.Exceptions.OperationCanceledException",
    };

    /// <summary>The add-in method that failed ("RevitGateway.RunAsync"): the first frame of the stack outside .NET's, Revit's and this shared code.</summary>
    public static string ActionOf(Exception error)
    {
        System.Reflection.MethodBase? method = new System.Diagnostics.StackTrace(error).GetFrames()
            .Select(f => f.GetMethod())
            .FirstOrDefault(m => m?.DeclaringType?.Namespace is { } ns
                && !ns.StartsWith("System") && !ns.StartsWith("Microsoft") && !ns.StartsWith("Autodesk") && ns != typeof(ErrorReport).Namespace);
        if (method is null)
        {
            return "A request";
        }

        // a lambda lives in a compiler-made class (<>c__DisplayClass…) as <RunAsync>b__0: name its real class and method
        Type type = method.DeclaringType!;
        while (type.Name.StartsWith('<') && type.DeclaringType is { } outer)
        {
            type = outer;
        }

        string name = method.Name.StartsWith('<') && method.Name.IndexOf('>') is > 1 and var end ? method.Name[1..end] : method.Name;
        return $"{type.Name}.{name}";
    }

    /// <summary>One line for the Revit journal and the status bar.</summary>
    public string Summary => $"{Product} {ProductVersion}: {Action} failed: {Error.GetType().Name}: {Error.Message}";

    /// <summary>The full report, as copied to the clipboard and written to the log.</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendLine($"{Product} error report");
        text.AppendLine($"Time:    {When:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine($"Add-in:  {Product} {ProductVersion}");
        text.AppendLine($"Revit:   {RevitVersion}");
        text.AppendLine($"Action:  {Action}");
        text.AppendLine($"Error:   {Error.GetType().FullName}: {Error.Message}");
        for (Exception? inner = Error.InnerException; inner is not null; inner = inner.InnerException)
        {
            text.AppendLine($"Inner:   {inner.GetType().FullName}: {inner.Message}");
        }

        text.AppendLine("Stack:");
        text.AppendLine(Error.StackTrace ?? "(none)");
        return text.ToString();
    }
}
