using Microsoft.Win32;

namespace ParameterSyncPro.Services;

/// <summary>Questions the Sync window asks the user (file dialogs); tests and in-Revit checks answer them.</summary>
public interface IUserPrompts
{
    /// <summary>Where to save; null when the user cancels.</summary>
    string? AskSavePath(string suggestedName);

    /// <summary>Which workbook to import; null when the user cancels.</summary>
    string? AskOpenPath();
}

/// <summary>The real dialogs.</summary>
public sealed class UserPrompts : IUserPrompts
{
    private const string Filter = "Excel workbook (*.xlsx)|*.xlsx";

    public string? AskSavePath(string suggestedName)
    {
        var dialog = new SaveFileDialog { FileName = suggestedName, DefaultExt = ".xlsx", Filter = Filter, OverwritePrompt = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? AskOpenPath()
    {
        var dialog = new OpenFileDialog { Filter = Filter, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
