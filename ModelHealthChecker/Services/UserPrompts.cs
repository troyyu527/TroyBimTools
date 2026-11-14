using Autodesk.Revit.UI;
using Microsoft.Win32;

namespace ModelHealthChecker.Services;

/// <summary>Questions the pane asks the user; faked in tests and in the unattended in-Revit checks.</summary>
public interface IUserPrompts
{
    /// <summary>A yes/no question; true when the user says yes.</summary>
    bool Confirm(string title, string message);

    /// <summary>Where to save a file; null when the user cancels.</summary>
    string? AskSavePath(string suggestedName, string filter);
}

/// <summary>The real prompts: Revit's TaskDialog and the Windows save dialog.</summary>
public sealed class RevitUserPrompts : IUserPrompts
{
    public bool Confirm(string title, string message)
    {
        var dialog = new TaskDialog(title)
        {
            MainInstruction = title,
            MainContent = message,
            CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
            DefaultButton = TaskDialogResult.No,
        };
        return dialog.Show() == TaskDialogResult.Yes;
    }

    public string? AskSavePath(string suggestedName, string filter)
    {
        var dialog = new SaveFileDialog { FileName = suggestedName, Filter = filter, AddExtension = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
