using Microsoft.Win32;

namespace AutoSheetGenerator.Services;

/// <summary>Questions the window asks the user (file dialogs); tests and in-Revit checks answer them.</summary>
public interface IUserPrompts
{
    /// <summary>The sheet list to load (.xlsx or .csv); null when the user cancels.</summary>
    string? AskSheetListPath();

    /// <summary>The folder to export into; null when the user cancels.</summary>
    string? AskExportFolder();

    /// <summary>Where to save a new starter list; null when the user cancels.</summary>
    string? AskNewListPath(string suggestedName);
}

/// <summary>The real dialogs.</summary>
public sealed class UserPrompts : IUserPrompts
{
    public string? AskSheetListPath()
    {
        var dialog = new OpenFileDialog { Filter = "Sheet list (*.xlsx;*.csv)|*.xlsx;*.csv", CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? AskNewListPath(string suggestedName)
    {
        var dialog = new SaveFileDialog { FileName = suggestedName, DefaultExt = ".xlsx", Filter = "Excel workbook (*.xlsx)|*.xlsx", OverwritePrompt = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? AskExportFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Export sheets to" };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
