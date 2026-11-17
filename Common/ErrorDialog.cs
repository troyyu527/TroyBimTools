using System.Diagnostics;
using System.IO;
using System.Windows;
using Autodesk.Revit.UI;

namespace TroyBimTools.Common;

/// <summary>
/// The dialog a user sees when an add-in hits a bug: what failed, with "Copy error report" (to paste to the
/// developer) and "Open log folder". Shown in an API context, so Revit stays responsive behind it.
/// </summary>
public static class ErrorDialog
{
    public static void Show(ErrorReport report, string logFile)
    {
        var dialog = new TaskDialog(report.Product)
        {
            MainIcon = TaskDialogIcon.TaskDialogIconError,
            MainInstruction = $"{report.Action} failed",
            MainContent = $"{report.Error.Message}\n\nThis looks like a bug in {report.Product}. The details are in its log; "
                + "copy the error report to send it to the developer. It holds no project or file names.",
            ExpandedContent = report.ToText(),
            CommonButtons = TaskDialogCommonButtons.Close,
        };
        dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Copy error report");
        dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Open log folder");

        switch (dialog.Show())
        {
            case TaskDialogResult.CommandLink1:
                Clipboard.SetText(report.ToText());
                break;
            case TaskDialogResult.CommandLink2 when Path.GetDirectoryName(logFile) is { } folder:
                Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
                break;
        }
    }
}
